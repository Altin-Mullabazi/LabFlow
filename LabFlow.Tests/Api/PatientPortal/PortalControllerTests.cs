using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using LabFlow.Api.Composition;
using LabFlow.Api.Controllers.PatientPortal;
using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Api.PatientPortal;

/// <summary>
/// PortalController over HTTP on a local port with the real composition root on PostgreSQL. SMS goes to a fake, so
/// the test can read the code and log in like a patient. Checks that patient and staff tokens are kept apart.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class PortalControllerTests : IAsyncLifetime
{
    private const string Password = "Correct-Pass-1";

    private readonly PostgreSqlFixture _db;
    private readonly FakeSmsSender _sms = new();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public PortalControllerTests(PostgreSqlFixture db)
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
        builder.Services.AddControllers().AddApplicationPart(typeof(PortalController).Assembly);
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<HttpExceptionHandler>();
        builder.Services.AddLabFlow(builder.Configuration);
        builder.Services.AddSingleton<ISmsSender>(_sms);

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

    [Fact]
    public async Task Requesting_a_code_is_always_202_with_an_empty_body()
    {
        var known = await VerifiedPatient();

        foreach (var number in new[] { known, "0000000000", TestPatientPortal.NewPersonalNumber() })
        {
            var response = await Send("POST", "/api/portal/otp", null, new RequestOtpBody(number));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }

        Assert.Single(_sms.Sent);
    }

    [Fact]
    public async Task A_wrong_code_is_403_and_the_right_code_gives_a_patient_token_that_reads_the_patients_reports()
    {
        var personalNumber = await VerifiedPatient();
        await Send("POST", "/api/portal/otp", null, new RequestOtpBody(personalNumber));

        var wrong = await Send("POST", "/api/portal/otp/verify", null, new VerifyOtpBody(personalNumber, "000000"));
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);

        var token = await PatientToken(personalNumber);
        var reports = await Send("GET", "/api/portal/reports", token);
        Assert.Equal(HttpStatusCode.OK, reports.StatusCode);
        Assert.Empty((await reports.Content.ReadFromJsonAsync<List<ReportSummary>>())!);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("GET", "/api/portal/reports/999999", token)).StatusCode);
    }

    [Fact]
    public async Task A_patient_token_is_rejected_on_staff_endpoints()
    {
        var token = await PatientToken(await VerifiedPatient(requestCode: true));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/requests/1/reports", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("POST", "/api/patients/search", token, new { personalNumber = "1" })).StatusCode);
    }

    [Fact]
    public async Task A_staff_token_is_rejected_on_the_patient_endpoints()
    {
        var staff = await StaffToken(EmployeeRole.LabEmployee);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/reports", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/reports/1", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/requests", staff)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("GET", "/api/requests/999999/reports", staff)).StatusCode); // still valid for staff
    }

    [Fact]
    public async Task The_patient_endpoints_need_a_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/reports", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/reports/1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/reports", "not-a-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("GET", "/api/portal/requests", null)).StatusCode);
    }

    [Fact]
    public async Task A_patient_token_reads_the_patients_own_requests_with_the_status_of_each_analysis()
    {
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        var personalNumber = await VerifiedPatient();
        var requestId = await CreateRequestOf(personalNumber, typeId, TestPatientPortal.RequestedAt);
        await Send("POST", "/api/portal/otp", null, new RequestOtpBody(personalNumber));
        var token = await PatientToken(personalNumber);

        var response = await Send("GET", "/api/portal/requests", token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("priority", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("clinicalNotes", body, StringComparison.OrdinalIgnoreCase);
        var summary = Assert.Single((await response.Content.ReadFromJsonAsync<List<PortalRequestSummary>>())!);
        Assert.Equal((requestId, TestPatientPortal.RequestedAt, "Registered"),
            (summary.RequestId, summary.RequestDate, summary.Status));
        var analysis = Assert.Single(summary.Analyses);
        Assert.Equal(("Complete blood count", "Requested"), (analysis.AnalysisTypeName, analysis.Status));
        Assert.StartsWith("T", analysis.AnalysisTypeCode);
    }

    [Fact]
    public async Task A_patient_does_not_see_the_requests_of_another_patient()
    {
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        var patientA = await VerifiedPatient();
        var patientB = await VerifiedPatient();
        var requestOfA = await CreateRequestOf(patientA, typeId, TestPatientPortal.RequestedAt);
        await CreateRequestOf(patientB, typeId, TestPatientPortal.RequestedAt);
        await Send("POST", "/api/portal/otp", null, new RequestOtpBody(patientA));
        var token = await PatientToken(patientA);

        var requests = (await (await Send("GET", "/api/portal/requests", token)).Content
            .ReadFromJsonAsync<List<PortalRequestSummary>>())!;

        Assert.Equal([requestOfA], requests.Select(r => r.RequestId));
    }

    private async Task<int> CreateRequestOf(string personalNumber, int typeId, DateTime requestedAt)
    {
        await using var ctx = _db.NewContext();
        var patientId = (await ctx.Set<Patient>().SingleAsync(p => p.PersonalNumber == personalNumber)).Id;
        var request = AnalysisRequest.Create(patientId, requestedAt, "secret notes", [(typeId, Priority.Urgent)]);
        ctx.Add(request);
        await ctx.SaveChangesAsync();
        return request.Id;
    }

    /// <summary>A patient with a verified phone; optionally a login code is requested at once.</summary>
    private async Task<string> VerifiedPatient(bool requestCode = false)
    {
        var id = await TestPatientPortal.CreatePatient(_db);
        await using var ctx = _db.NewContext();
        var patient = await ctx.Set<Patient>().SingleAsync(p => p.Id == id);
        patient.VerifyPhone(DateTime.UtcNow.AddDays(-1));
        await ctx.SaveChangesAsync();
        if (requestCode)
        {
            await Send("POST", "/api/portal/otp", null, new RequestOtpBody(patient.PersonalNumber));
        }

        return patient.PersonalNumber;
    }

    /// <summary>Logs in with the code of the last SMS.</summary>
    private async Task<string> PatientToken(string personalNumber)
    {
        var code = Regex.Match(_sms.Sent[^1].Message, @"\b\d{6}\b").Value;
        var response = await Send("POST", "/api/portal/otp/verify", null, new VerifyOtpBody(personalNumber, code));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await response.Content.ReadFromJsonAsync<AuthToken>())!;
        Assert.True(token.ExpiresAtUtc > DateTime.UtcNow);
        return token.AccessToken;
    }

    private async Task<string> StaffToken(EmployeeRole role)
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
