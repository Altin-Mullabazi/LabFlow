using System.Net;
using System.Net.Http.Json;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Tests.Integration.Concurrency;
using Xunit;
using static LabFlow.Tests.Api.LabProcessing.LabFlowApiHost;

namespace LabFlow.Tests.Api.LabProcessing;

/// <summary>
/// SamplesController and AnalysisProcessesController over HTTP, with the real composition root on PostgreSQL,
/// real staff accounts and tokens from the login endpoint (<see cref="LabFlowApiHost"/>).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class LabProcessingControllersTests : IAsyncLifetime
{
    private readonly PostgreSqlFixture _db;
    private LabFlowApiHost _api = null!;

    public LabProcessingControllersTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    public async Task InitializeAsync() => _api = await LabFlowApiHost.Start(_db);

    public async Task DisposeAsync() => await _api.DisposeAsync();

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

        // A barcode the generator never produces: the database is shared with tests that register samples.
        var byBarcode = await Problem(await Send("GET", "/api/samples/by-barcode/S-0000-000000", staff.Token));
        var byId = await Problem(await Send("GET", "/api/samples/999999", staff.Token));
        var notAnId = await Send("GET", "/api/samples/S-0000-000000", staff.Token);

        Assert.Equal("No sample has the barcode 'S-0000-000000'.", byBarcode.Detail);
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
        var (patientId, requestedAnalysisId, typeCode, typeName) = await _api.RequestWithOneBloodAnalysisOfType();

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
        Assert.Equal([new WorklistItem(processId, sampleId, requestedAnalysisId, "Assigned", "Routine", typeCode, typeName)], worklist);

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
        Assert.Equal((typeCode, typeName), (process.AnalysisTypeCode, process.AnalysisTypeName));

        Assert.Empty(await Get<List<WorklistItem>>($"/api/employees/{technician.EmployeeId}/worklist?page=1&pageSize=20", technician.Token));
    }

    private Task<Staff> Login(EmployeeRole role) => _api.NewStaff(role);

    private Task<(int PatientId, int RequestedAnalysisId)> RequestWithOneBloodAnalysis() => _api.RequestWithOneBloodAnalysis();

    private Task<T> Get<T>(string path, string token) => _api.Get<T>(path, token);

    private Task<HttpResponseMessage> Send(string method, string path, string? token, object? body = null) =>
        _api.Send(method, path, token, body);
}
