using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LabFlow.Api.Composition;
using LabFlow.Api.Controllers.PatientPortal;
using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Api.PatientPortal;

/// <summary>
/// AnalysisTypesController over HTTP on a local port, with the real composition root on PostgreSQL and tokens from the
/// staff login endpoint. Mirrors PatientsControllerTests.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisTypesControllerTests : IAsyncLifetime
{
    private const string Password = "Correct-Pass-1";

    private readonly PostgreSqlFixture _db;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public AnalysisTypesControllerTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LabFlow"] = _db.ConnectionString,
            ["Jwt:Key"] = "test-only-signing-key-0123456789-abcdefghij"
        });
        builder.Services.AddControllers().AddApplicationPart(typeof(AnalysisTypesController).Assembly);
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<HttpExceptionHandler>();
        builder.Services.AddLabFlow(builder.Configuration);

        _app = builder.Build();
        _app.UseExceptionHandler();
        _app.UseAuthorization();
        _app.MapControllers();
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _client = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    public static TheoryData<string, string> Endpoints => new()
    {
        { "GET", "/api/analysis-types" },
        { "POST", "/api/analysis-types" },
        { "PUT", "/api/analysis-types/5" }
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Every_endpoint_returns_401_without_a_token(string method, string path)
    {
        var response = await Send(method, path, null, method == "GET" ? null : new { });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static CreateAnalysisTypeBody NewType(string code, string name = "Ferritin") => new(code, name, "Iron stores", "Blood", 60);

    [Fact]
    public async Task An_Administrator_creates_and_updates_a_type_and_it_is_listed()
    {
        var admin = await Login(EmployeeRole.Administrator);
        var code = TestPatientPortal.NewCode();

        var create = await Send("POST", "/api/analysis-types", admin, NewType(code));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<CreateAnalysisTypeResponse>())!.AnalysisTypeId;

        var update = await Send("PUT", $"/api/analysis-types/{id}", admin, new UpdateAnalysisTypeBody("Ferritin (serum)", "Iron", "Serum", 90));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var list = await Send("GET", "/api/analysis-types", admin);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var type = (await list.Content.ReadFromJsonAsync<List<AnalysisTypeDetail>>())!.Single(t => t.AnalysisTypeId == id);
        Assert.Equal(new AnalysisTypeDetail(id, code, "Ferritin (serum)", "Iron", "Serum", 90), type);
    }

    [Fact]
    public async Task A_LabEmployee_may_list_but_gets_403_on_create_and_update()
    {
        var labEmployee = await Login(EmployeeRole.LabEmployee);
        var id = await TestPatientPortal.CreateAnalysisType(_db);

        Assert.Equal(HttpStatusCode.OK, (await Send("GET", "/api/analysis-types", labEmployee)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Send("POST", "/api/analysis-types", labEmployee, NewType(TestPatientPortal.NewCode()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Send("PUT", $"/api/analysis-types/{id}", labEmployee, new UpdateAnalysisTypeBody("X", "D", "Blood", 30))).StatusCode);
    }

    [Fact]
    public async Task A_duplicate_code_is_409_an_empty_name_is_422_and_an_unknown_id_is_404()
    {
        var admin = await Login(EmployeeRole.Administrator);
        var code = TestPatientPortal.NewCode();
        Assert.Equal(HttpStatusCode.Created, (await Send("POST", "/api/analysis-types", admin, NewType(code))).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await Send("POST", "/api/analysis-types", admin, NewType(code))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await Send("POST", "/api/analysis-types", admin, NewType(TestPatientPortal.NewCode(), name: ""))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await Send("PUT", "/api/analysis-types/999999", admin, new UpdateAnalysisTypeBody("X", "D", "Blood", 30))).StatusCode);
    }

    private async Task<string> Login(EmployeeRole role)
    {
        var employeeId = await TestEmployees.Create(_db, role);
        var email = TestEmployees.NewEmail();
        using (var scope = _app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>().CreateAccount(employeeId, email, Password);
        }

        var response = await _client.PostAsJsonAsync("/api/staff/auth/login", new StaffLoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StaffLoginResponse>())!.AccessToken;
    }

    private Task<HttpResponseMessage> Send(string method, string path, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }
}
