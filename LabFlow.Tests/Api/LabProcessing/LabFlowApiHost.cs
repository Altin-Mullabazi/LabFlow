using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LabFlow.Api.Composition;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Api.LabProcessing;

/// <summary>
/// The API on a local port with the real composition root (AddLabFlow) on the PostgreSQL fixture, real staff accounts
/// and tokens from the login endpoint. The pipeline mirrors Program.cs (UseExceptionHandler, UseAuthorization,
/// MapControllers). An optional <see cref="ISmsSender"/> replaces the real one, so a test can read the codes sent.
/// </summary>
internal sealed class LabFlowApiHost : IAsyncDisposable
{
    public const string Password = "Correct-Pass-1";

    /// <summary>The signing key of the host's staff and patient tokens.</summary>
    public const string JwtKey = "test-only-signing-key-0123456789-abcdefghij";

    private readonly PostgreSqlFixture _db;
    private readonly WebApplication _app;

    private LabFlowApiHost(PostgreSqlFixture db, WebApplication app, HttpClient client)
    {
        _db = db;
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    public static async Task<LabFlowApiHost> Start(PostgreSqlFixture db, ISmsSender? smsSender = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LabFlow"] = db.ConnectionString,
            ["Jwt:Key"] = JwtKey
        });
        builder.Services.AddControllers().AddApplicationPart(typeof(SamplesController).Assembly);
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<HttpExceptionHandler>();
        builder.Services.AddLabFlow(builder.Configuration);
        if (smsSender is not null)
        {
            builder.Services.AddSingleton(smsSender);
        }

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new LabFlowApiHost(db, app, new HttpClient { BaseAddress = new Uri(address) });
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    public sealed record Staff(int EmployeeId, string Email, string Token);

    /// <summary>An employee with a real staff account, logged in through the API.</summary>
    public async Task<Staff> NewStaff(EmployeeRole role)
    {
        var employeeId = await TestEmployees.Create(_db, role);
        var email = TestEmployees.NewEmail();
        using (var scope = _app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>().CreateAccount(employeeId, email, Password);
        }

        return new Staff(employeeId, email, await Login(email, Password));
    }

    public async Task<string> Login(string email, string password)
    {
        var response = await TryLogin(email, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StaffLoginResponse>())!.AccessToken;
    }

    public Task<HttpResponseMessage> TryLogin(string email, string password) =>
        Client.PostAsJsonAsync("/api/staff/auth/login", new StaffLoginRequest(email, password));

    /// <summary>A patient with an open request for one Routine Blood analysis, requested shortly before now.</summary>
    public async Task<(int PatientId, int RequestedAnalysisId)> RequestWithOneBloodAnalysis()
    {
        var (patientId, requestedAnalysisId, _, _) = await RequestWithOneBloodAnalysisOfType();
        return (patientId, requestedAnalysisId);
    }

    /// <summary>Like <see cref="RequestWithOneBloodAnalysis"/>, with the code and name of the new analysis type.</summary>
    public async Task<(int PatientId, int RequestedAnalysisId, string TypeCode, string TypeName)> RequestWithOneBloodAnalysisOfType()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var type = AnalysisType.Create(TestPatientPortal.NewCode(), "Complete blood count", "Differential", "Blood", 30);
        await using var ctx = _db.NewContext();
        ctx.Add(type);
        await UnitOfWork(ctx).SaveChanges();
        var request = AnalysisRequest.Create(patientId, DateTime.UtcNow.AddHours(-2), "", [(type.Id, Priority.Routine)]);
        ctx.Add(request);
        await UnitOfWork(ctx).SaveChanges();
        return (patientId, request.Items.Single().Id, type.Code, type.Name);
    }

    public async Task<T> Get<T>(string path, string token)
    {
        var response = await Send("GET", path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    public static async Task<ProblemDetails> Problem(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;

    public Task<HttpResponseMessage> Send(string method, string path, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(request);
    }
}
