using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LabFlow.Api.Composition;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.LabProcessing.Dtos;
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
/// SamplesController and AnalysisProcessesController over HTTP on a local port, with the real composition root
/// (AddLabFlow) on PostgreSQL, real staff accounts and tokens from the login endpoint. The pipeline mirrors
/// Program.cs (UseExceptionHandler, UseAuthorization, MapControllers).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class LabProcessingControllersTests : IAsyncLifetime
{
    private const string Password = "Correct-Pass-1";

    private readonly PostgreSqlFixture _db;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public LabProcessingControllersTests(PostgreSqlFixture db)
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
        builder.Services.AddControllers().AddApplicationPart(typeof(SamplesController).Assembly);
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
        { "POST", "/api/samples" },
        { "GET", "/api/samples/by-barcode/S-2026-000001" },
        { "GET", "/api/samples/5" },
        { "GET", "/api/samples/5/processes" },
        { "POST", "/api/samples/5/receive" },
        { "POST", "/api/samples/5/complete" },
        { "POST", "/api/samples/5/cancel" },
        { "POST", "/api/analysis-processes" },
        { "POST", "/api/analysis-processes/5/start" },
        { "POST", "/api/analysis-processes/5/cancel" },
        { "POST", "/api/analysis-processes/5/result" },
        { "GET", "/api/employees/5/worklist" }
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Every_endpoint_returns_401_without_a_token(string method, string path)
    {
        var response = await Send(method, path, null, method == "POST" ? new { } : null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Completing_a_sample_is_403_for_a_technician_and_reaches_the_service_logic_for_a_lab_employee()
    {
        var technician = await Login(EmployeeRole.Technician);
        var labEmployee = await Login(EmployeeRole.LabEmployee);

        var forbidden = await Send("POST", "/api/samples/999999/complete", technician.Token);
        var notFound = await Send("POST", "/api/samples/999999/complete", labEmployee.Token);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task By_barcode_and_by_id_go_to_their_own_actions()
    {
        var staff = await Login(EmployeeRole.LabEmployee);

        var byBarcode = await Problem(await Send("GET", "/api/samples/by-barcode/S-2026-000001", staff.Token));
        var byId = await Problem(await Send("GET", "/api/samples/999999", staff.Token));
        var notAnId = await Send("GET", "/api/samples/S-2026-000001", staff.Token);

        Assert.Equal("No sample has the barcode 'S-2026-000001'.", byBarcode.Detail);
        Assert.Equal("Sample 999999 does not exist.", byId.Detail);
        Assert.Equal(HttpStatusCode.NotFound, notAnId.StatusCode); // no route: {id:int} does not match a barcode
        Assert.Empty(await notAnId.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_missing_sample_is_404_with_ProblemDetails()
    {
        var staff = await Login(EmployeeRole.LabEmployee);

        var response = await Send("GET", "/api/samples/999999/processes", staff.Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await Problem(response);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Sample 999999 does not exist.", problem.Detail);
    }

    [Fact]
    public async Task The_full_flow_from_registration_to_result_works_over_HTTP()
    {
        var labEmployee = await Login(EmployeeRole.LabEmployee);
        var technician = await Login(EmployeeRole.Technician);
        var (patientId, requestedAnalysisId) = await RequestWithOneBloodAnalysis();

        // Register and receive the sample.
        var register = await Send("POST", "/api/samples", labEmployee.Token,
            new RegisterSampleBody(patientId, "Blood", DateTime.UtcNow.AddMinutes(-30)));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var sampleId = (await register.Content.ReadFromJsonAsync<RegisterSampleResponse>())!.SampleId;
        Assert.Equal($"/api/samples/{sampleId}", register.Headers.Location!.AbsolutePath);
        Assert.Equal(HttpStatusCode.NoContent, (await Send("POST", $"/api/samples/{sampleId}/receive", labEmployee.Token)).StatusCode);

        var sample = await Get<SampleDetail>($"/api/samples/{sampleId}", labEmployee.Token);
        Assert.Equal("Received", sample.Status);
        Assert.Equal(sampleId, (await Get<SampleDetail>($"/api/samples/by-barcode/{sample.Barcode}", labEmployee.Token)).SampleId);

        // Assign to the technician; a second assignment of the same analysis is a conflict.
        var assign = await Send("POST", "/api/analysis-processes", labEmployee.Token,
            new AssignAnalysisBody(sampleId, requestedAnalysisId, technician.EmployeeId));
        Assert.Equal(HttpStatusCode.Created, assign.StatusCode);
        var processId = (await assign.Content.ReadFromJsonAsync<AssignAnalysisResponse>())!.ProcessId;
        Assert.Equal($"/api/analysis-processes/{processId}", assign.Headers.Location!.OriginalString);

        var again = await Send("POST", "/api/analysis-processes", labEmployee.Token,
            new AssignAnalysisBody(sampleId, requestedAnalysisId, technician.EmployeeId));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(409, (await Problem(again)).Status);

        var worklist = await Get<List<WorklistItem>>($"/api/employees/{technician.EmployeeId}/worklist", technician.Token);
        Assert.Equal([new WorklistItem(processId, sampleId, requestedAnalysisId, "Assigned", "Routine")], worklist);

        // The technician starts the process and records the result.
        Assert.Equal(HttpStatusCode.NoContent,
            (await Send("POST", $"/api/analysis-processes/{processId}/start", technician.Token)).StatusCode);
        var record = await Send("POST", $"/api/analysis-processes/{processId}/result", technician.Token,
            new RecordResultBody("5.4", "mmol/L", "3.9-5.6", null));
        Assert.Equal(HttpStatusCode.Created, record.StatusCode);
        var resultId = (await record.Content.ReadFromJsonAsync<RecordResultResponse>())!.ResultId;
        Assert.True(resultId > 0);

        var process = Assert.Single(await Get<List<ProcessSummary>>($"/api/samples/{sampleId}/processes", labEmployee.Token));
        Assert.Equal(processId, process.ProcessId);
        Assert.Equal("Completed", process.Status);
        Assert.Equal("Entered", process.ResultStatus);

        Assert.Empty(await Get<List<WorklistItem>>($"/api/employees/{technician.EmployeeId}/worklist?page=1&pageSize=20", technician.Token));
    }

    private sealed record Staff(int EmployeeId, string Token);

    /// <summary>An employee with a real staff account, logged in through the API.</summary>
    private async Task<Staff> Login(EmployeeRole role)
    {
        var employeeId = await TestEmployees.Create(_db, role);
        var email = TestEmployees.NewEmail();
        using (var scope = _app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>().CreateAccount(employeeId, email, Password);
        }

        var response = await _client.PostAsJsonAsync("/api/staff/auth/login", new StaffLoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new Staff(employeeId, (await response.Content.ReadFromJsonAsync<StaffLoginResponse>())!.AccessToken);
    }

    /// <summary>A patient with an open request for one Routine Blood analysis, requested shortly before now.</summary>
    private async Task<(int PatientId, int RequestedAnalysisId)> RequestWithOneBloodAnalysis()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        await using var ctx = _db.NewContext();
        var request = AnalysisRequest.Create(patientId, DateTime.UtcNow.AddHours(-2), "", [(typeId, Priority.Routine)]);
        ctx.Add(request);
        await UnitOfWork(ctx).SaveChanges();
        return (patientId, request.Items.Single().Id);
    }

    private async Task<T> Get<T>(string path, string token)
    {
        var response = await Send("GET", path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ProblemDetails> Problem(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;

    private Task<HttpResponseMessage> Send(string method, string path, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }
}
