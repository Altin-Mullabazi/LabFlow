using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Application.Shared.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace LabFlow.Tests.Api.Security;

/// <summary>
/// Staff authentication end to end on a local port, with the account gateway simulated (DDD 0.7):
/// login, 401 for wrong password or deactivated account, and role/permission changes that take effect at once.
/// The pipeline mirrors Program.cs (UseExceptionHandler, UseAuthorization; authentication is added by the host).
/// </summary>
public class StaffSecurityTests : IAsyncLifetime
{
    private const string Key = "test-only-signing-key-0123456789-abcdefghij";
    private const string Email = "tech@labflow.test";
    private const string Password = "Correct-Pass-1";

    private readonly FakeStaffAccountGateway _accounts = new();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _accounts.Add(7, Email, Password, Roles.Technician);
        _app = await Start(new Dictionary<string, string?> { ["Jwt:Key"] = Key }, _accounts);
        _client = Client(_app);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Login_with_correct_credentials_returns_a_token_that_opens_staff_endpoints()
    {
        var token = await Login(Email, Password);

        var me = await Get("/me", token);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("Staff|7|Technician|False", await me.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_with_a_wrong_password_returns_401()
    {
        var response = await _client.PostAsJsonAsync("/api/staff/auth/login", new StaffLoginRequest(Email, "wrong"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Requests_without_a_token_or_with_a_foreign_token_return_401()
    {
        var foreign = new StaffTokenService(Options.Create(new StaffTokenOptions { Key = new string('x', 48) }), new SystemClock())
            .CreateToken(7).AccessToken;

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get("/me", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get("/me", foreign)).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_gets_401_even_with_a_valid_token_and_cannot_log_in()
    {
        var token = await Login(Email, Password);

        await _accounts.SetActive(7, false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get("/me", token)).StatusCode);
        var login = await _client.PostAsJsonAsync("/api/staff/auth/login", new StaffLoginRequest(Email, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task A_role_change_takes_effect_immediately_with_the_same_token()
    {
        var token = await Login(Email, Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get("/admin", token)).StatusCode);

        _accounts.Get(7).Role = Roles.Administrator;
        Assert.Equal(HttpStatusCode.OK, (await Get("/admin", token)).StatusCode);

        _accounts.Get(7).Role = Roles.Technician;
        Assert.Equal(HttpStatusCode.Forbidden, (await Get("/admin", token)).StatusCode);
    }

    [Fact]
    public async Task A_permission_change_takes_effect_immediately_with_the_same_token()
    {
        var token = await Login(Email, Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get("/reopen", token)).StatusCode);

        await _accounts.SetPermission(7, Permissions.CanReopenAnalysis, granted: true);
        Assert.Equal(HttpStatusCode.OK, (await Get("/reopen", token)).StatusCode);
        Assert.EndsWith("|True", await (await Get("/me", token)).Content.ReadAsStringAsync());

        await _accounts.SetPermission(7, Permissions.CanReopenAnalysis, granted: false);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get("/reopen", token)).StatusCode);
    }

    [Fact]
    public async Task The_account_state_is_read_on_every_request()
    {
        var token = await Login(Email, Password);
        var before = _accounts.StateReads;

        await Get("/me", token);
        await Get("/me", token);

        Assert.Equal(before + 2, _accounts.StateReads);
    }

    [Fact]
    public async Task ChangePassword_requires_the_current_password_and_then_the_new_one_works()
    {
        var token = await Login(Email, Password);

        var wrong = await Post("/api/staff/auth/change-password", new ChangePasswordRequest("wrong", "New-Pass-123"), token);
        var ok = await Post("/api/staff/auth/change-password", new ChangePasswordRequest(Password, "New-Pass-123"), token);
        var anonymous = await Post("/api/staff/auth/change-password", new ChangePasswordRequest(Password, "Other-Pass-1"), null);

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.NotNull(await Login(Email, "New-Pass-123"));
    }

    [Fact]
    public async Task The_app_does_not_start_without_a_valid_Jwt_key()
    {
        await Assert.ThrowsAsync<OptionsValidationException>(() =>
            Start(new Dictionary<string, string?> { ["Jwt:Key"] = "short" }, new FakeStaffAccountGateway()));
    }

    private async Task<string> Login(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/staff/auth/login", new StaffLoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StaffLoginResponse>())!.AccessToken;
    }

    private Task<HttpResponseMessage> Get(string path, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> Post<T>(string path, T body, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private static async Task<WebApplication> Start(Dictionary<string, string?> settings, IStaffAccountGateway accounts)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);

        builder.Services.AddControllers().AddApplicationPart(typeof(StaffAuthController).Assembly);
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<HttpExceptionHandler>();
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddSingleton(accounts);
        builder.Services.AddSingleton<IStaffTokenService, StaffTokenService>();
        builder.Services.AddStaffSecurity(builder.Configuration);

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthorization();
        app.MapControllers();
        app.MapGet("/me", (ICurrentUser u) =>
                $"{u.Kind}|{u.EmployeeId}|{u.Role}|{u.HasPermission(Permissions.CanReopenAnalysis)}")
            .RequireAuthorization(StaffPolicies.Staff);
        app.MapGet("/admin", () => Results.Ok()).RequireAuthorization(Roles.Administrator);
        app.MapGet("/reopen", () => Results.Ok()).RequireAuthorization(Permissions.CanReopenAnalysis);
        await app.StartAsync();
        return app;
    }

    private static HttpClient Client(WebApplication app)
    {
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new HttpClient { BaseAddress = new Uri(address) };
    }
}
