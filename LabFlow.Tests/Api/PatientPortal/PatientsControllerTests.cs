using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LabFlow.Api.Composition;
using LabFlow.Api.Controllers.PatientPortal;
using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Queries;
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
/// PatientsController over HTTP on a local port, with the real composition root on PostgreSQL and tokens from the
/// staff login endpoint; SMS goes to the simulated sender. Mirrors LabProcessingControllersTests.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class PatientsControllerTests : IAsyncLifetime
{
    private const string Password = "Correct-Pass-1";

    private readonly PostgreSqlFixture _db;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public PatientsControllerTests(PostgreSqlFixture db)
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
        builder.Services.AddControllers().AddApplicationPart(typeof(PatientsController).Assembly);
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
        { "POST", "/api/patients" },
        { "POST", "/api/patients/search" },
        { "PUT", "/api/patients/5/phone" },
        { "POST", "/api/patients/5/phone-code" },
        { "POST", "/api/patients/5/phone-confirmation" }
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Every_endpoint_returns_401_without_a_token(string method, string path)
    {
        var response = await Send(method, path, null, new { });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static object NewPatient(string personalNumber, string gender = "Female") => new
    {
        personalNumber, firstName = "Arta", lastName = "Krasniqi", dateOfBirth = "1990-05-01", gender,
        phone = "044 123 456", address = "Prishtina"
    };

    [Fact]
    public async Task Register_search_change_phone_and_send_code_over_HTTP()
    {
        var staff = await Login(EmployeeRole.LabEmployee);
        var personalNumber = TestPatientPortal.NewPersonalNumber();

        var register = await Send("POST", "/api/patients", staff, NewPatient(personalNumber));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var id = (await register.Content.ReadFromJsonAsync<RegisterPatientResponse>())!.PatientId;

        var search = await Send("POST", "/api/patients/search", staff, new FindPatientBody(personalNumber));
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.Equal(new PatientInfo(id, personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), "Female"),
            await search.Content.ReadFromJsonAsync<PatientInfo>());
        Assert.DoesNotContain("phone", await search.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        Assert.Equal(HttpStatusCode.NoContent, (await Send("PUT", $"/api/patients/{id}/phone", staff, new ChangePhoneBody("049 222 333"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send("POST", $"/api/patients/{id}/phone-code", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send("POST", $"/api/patients/{id}/phone-code", staff)).StatusCode); // 60 s limit
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send("POST", $"/api/patients/{id}/phone-confirmation", staff, new ConfirmPhoneBody("000000"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send("POST", "/api/patients", staff, NewPatient(personalNumber))).StatusCode);
    }

    [Fact]
    public async Task A_technician_may_search_but_not_register()
    {
        var technician = await Login(EmployeeRole.Technician);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await Send("POST", "/api/patients", technician, NewPatient(TestPatientPortal.NewPersonalNumber()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await Send("POST", "/api/patients/search", technician, new FindPatientBody("0000000001"))).StatusCode);
    }

    [Fact]
    public async Task An_unknown_gender_name_or_an_invalid_phone_is_400()
    {
        var staff = await Login(EmployeeRole.LabEmployee);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send("POST", "/api/patients", staff, NewPatient(TestPatientPortal.NewPersonalNumber(), "Unknown"))).StatusCode);
        var id = await TestPatientPortal.CreatePatient(_db);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send("PUT", $"/api/patients/{id}/phone", staff, new ChangePhoneBody("12"))).StatusCode);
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
