using System.Net;
using System.Net.Http.Json;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Tests.Integration.Concurrency;
using Xunit;
using static LabFlow.Tests.Api.LabProcessing.LabFlowApiHost;

namespace LabFlow.Tests.Api.LabProcessing;

/// <summary>
/// ResultsController and EmployeesController over HTTP, with the real composition root on PostgreSQL, real staff
/// accounts and tokens from the login endpoint (<see cref="LabFlowApiHost"/>).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class ResultsAndEmployeesControllersTests : IAsyncLifetime
{
    private readonly PostgreSqlFixture _db;
    private LabFlowApiHost _api = null!;

    public ResultsAndEmployeesControllersTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    public async Task InitializeAsync() => _api = await LabFlowApiHost.Start(_db);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    public static TheoryData<string, string> ResultEndpoints => new()
    {
        { "POST", "/api/results/5/validate" },
        { "POST", "/api/results/5/reject" },
        { "GET", "/api/results/pending-validation" }
    };

    public static TheoryData<string, string> EmployeeEndpoints => new()
    {
        { "POST", "/api/employees" },
        { "GET", "/api/employees" },
        { "GET", "/api/employees/5" },
        { "PUT", "/api/employees/5" },
        { "POST", "/api/employees/5/role" },
        { "POST", "/api/employees/5/permissions" },
        { "POST", "/api/employees/5/deactivate" },
        { "POST", "/api/employees/5/activate" }
    };

    [Theory]
    [MemberData(nameof(ResultEndpoints))]
    [MemberData(nameof(EmployeeEndpoints))]
    public async Task Every_new_endpoint_returns_401_without_a_token(string method, string path)
    {
        var response = await _api.Send(method, path, null, Body(path, method));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(EmployeeEndpoints))]
    public async Task Lab_employees_and_technicians_get_403_on_every_employee_endpoint(string method, string path)
    {
        var labEmployee = await _api.NewStaff(EmployeeRole.LabEmployee);
        var technician = await _api.NewStaff(EmployeeRole.Technician);

        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send(method, path, labEmployee.Token, Body(path, method))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send(method, path, technician.Token, Body(path, method))).StatusCode);
    }

    [Theory]
    [MemberData(nameof(ResultEndpoints))]
    public async Task Administrators_get_403_on_every_result_endpoint(string method, string path)
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);

        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send(method, path, admin.Token)).StatusCode);
    }

    [Fact]
    public async Task The_worklist_route_still_goes_to_AnalysisProcessesController()
    {
        var technician = await _api.NewStaff(EmployeeRole.Technician);

        Assert.Empty(await _api.Get<List<WorklistItem>>($"/api/employees/{technician.EmployeeId}/worklist", technician.Token));
    }

    [Fact]
    public async Task An_administrator_manages_a_technician_over_HTTP()
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var personalNumber = Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();
        var email = $"tech-{Guid.NewGuid():N}@labflow.test";

        // Create: 201 with the temporary password, never cached.
        var create = await _api.Send("POST", "/api/employees", admin.Token,
            new { personalNumber, fullName = "New Technician", email, role = "Technician", specialization = "Hematology" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.True(create.Headers.CacheControl?.NoStore);
        var created = (await create.Content.ReadFromJsonAsync<CreateEmployeeResponse>())!;
        Assert.False(string.IsNullOrWhiteSpace(created.TemporaryPassword));
        Assert.Equal($"/api/employees/{created.EmployeeId}", create.Headers.Location!.OriginalString);

        var detail = await _api.Get<EmployeeDetail>($"/api/employees/{created.EmployeeId}", admin.Token);
        Assert.Equal(new EmployeeDetail(created.EmployeeId, personalNumber, "New Technician", email, "Technician",
            "Hematology", IsActive: true, CanReopenAnalysis: false), detail);
        Assert.Contains(await _api.Get<List<EmployeeDetail>>("/api/employees", admin.Token), e => e.EmployeeId == created.EmployeeId);

        // The technician logs in with the temporary password; deactivation blocks it, activation restores it.
        await _api.Login(email, created.TemporaryPassword);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _api.Send("POST", $"/api/employees/{created.EmployeeId}/deactivate", admin.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.TryLogin(email, created.TemporaryPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _api.Send("POST", $"/api/employees/{created.EmployeeId}/activate", admin.Token)).StatusCode);
        await _api.Login(email, created.TemporaryPassword);

        // Profile, role (by number too) and permission.
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("PUT", $"/api/employees/{created.EmployeeId}", admin.Token,
            new UpdateEmployeeBody("Renamed Technician", email, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/employees/{created.EmployeeId}/role", admin.Token,
            new { role = (int)EmployeeRole.LabEmployee })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/employees/{created.EmployeeId}/permissions",
            admin.Token, new SetPermissionBody(Permissions.CanReopenAnalysis, true))).StatusCode);
        var changed = await _api.Get<EmployeeDetail>($"/api/employees/{created.EmployeeId}", admin.Token);
        Assert.Equal(("Renamed Technician", "LabEmployee", (string?)null, true),
            (changed.FullName, changed.Role, changed.Specialization, changed.CanReopenAnalysis));

        // Errors.
        var ownRole = await _api.Send("POST", $"/api/employees/{admin.EmployeeId}/role", admin.Token, new { role = "Technician" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ownRole.StatusCode);

        var unknownPermission = await _api.Send("POST", $"/api/employees/{created.EmployeeId}/permissions", admin.Token,
            new SetPermissionBody("CanDoAnything", true));
        Assert.Equal(HttpStatusCode.BadRequest, unknownPermission.StatusCode);

        var duplicate = await _api.Send("POST", "/api/employees", admin.Token,
            new { personalNumber, fullName = "Other", email = $"other-{Guid.NewGuid():N}@labflow.test", role = "Technician" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var missing = await _api.Send("GET", "/api/employees/999999", admin.Token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(404, (await Problem(missing)).Status);
    }

    [Fact]
    public async Task A_result_is_validated_by_another_technician_once_over_HTTP()
    {
        var labEmployee = await _api.NewStaff(EmployeeRole.LabEmployee);
        var technicianA = await _api.NewStaff(EmployeeRole.Technician);
        var technicianB = await _api.NewStaff(EmployeeRole.Technician);
        var resultId = await RecordResult(labEmployee, technicianA);

        Assert.Contains(resultId, await PendingResultIds(technicianB));
        Assert.DoesNotContain(resultId, await PendingResultIds(technicianA));

        var own = await _api.Send("POST", $"/api/results/{resultId}/validate", technicianA.Token);
        Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode);

        var validate = await _api.Send("POST", $"/api/results/{resultId}/validate", technicianB.Token);
        Assert.Equal(HttpStatusCode.NoContent, validate.StatusCode);
        Assert.DoesNotContain(resultId, await PendingResultIds(technicianB));

        var again = await _api.Send("POST", $"/api/results/{resultId}/validate", technicianB.Token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        var reject = await _api.Send("POST", $"/api/results/{resultId}/reject", technicianB.Token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reject.StatusCode);
    }

    [Fact]
    public async Task A_result_can_be_rejected_by_another_technician_over_HTTP()
    {
        var labEmployee = await _api.NewStaff(EmployeeRole.LabEmployee);
        var technicianA = await _api.NewStaff(EmployeeRole.Technician);
        var technicianB = await _api.NewStaff(EmployeeRole.Technician);
        var resultId = await RecordResult(labEmployee, technicianA);

        var reject = await _api.Send("POST", $"/api/results/{resultId}/reject", technicianB.Token);

        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);
        Assert.DoesNotContain(resultId, await PendingResultIds(technicianB));
    }

    /// <summary>Register, receive and assign a sample to <paramref name="technician"/>, who starts it and records a result.</summary>
    private async Task<int> RecordResult(Staff labEmployee, Staff technician)
    {
        var (patientId, requestedAnalysisId) = await _api.RequestWithOneBloodAnalysis();
        var register = await _api.Send("POST", "/api/samples", labEmployee.Token,
            new RegisterSampleBody(patientId, "Blood", DateTime.UtcNow.AddMinutes(-30)));
        var sampleId = (await register.Content.ReadFromJsonAsync<RegisterSampleResponse>())!.SampleId;
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/samples/{sampleId}/receive", labEmployee.Token)).StatusCode);
        var assign = await _api.Send("POST", "/api/analysis-processes", labEmployee.Token,
            new AssignAnalysisBody(sampleId, requestedAnalysisId, technician.EmployeeId));
        var processId = (await assign.Content.ReadFromJsonAsync<AssignAnalysisResponse>())!.ProcessId;
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/analysis-processes/{processId}/start", technician.Token)).StatusCode);
        var record = await _api.Send("POST", $"/api/analysis-processes/{processId}/result", technician.Token,
            new RecordResultBody("5.4", "mmol/L", "3.9-5.6", null));
        Assert.Equal(HttpStatusCode.Created, record.StatusCode);
        return (await record.Content.ReadFromJsonAsync<RecordResultResponse>())!.ResultId;
    }

    /// <summary>All pages: the database is shared with other tests, so the result may be past the first page.</summary>
    private async Task<List<int>> PendingResultIds(Staff technician)
    {
        var ids = new List<int>();
        for (var page = 1; ; page++)
        {
            var items = await _api.Get<List<PendingResultItem>>(
                $"/api/results/pending-validation?page={page}&pageSize=100", technician.Token);
            ids.AddRange(items.Select(i => i.ResultId));
            if (items.Count < 100) return ids;
        }
    }

    /// <summary>A body for endpoints that take one, so the request reaches the authorization step and the service.</summary>
    private static object? Body(string path, string method) => (method, path) switch
    {
        ("POST", "/api/employees") => new { personalNumber = "1234567890", fullName = "X", email = "x@labflow.test", role = "Technician" },
        ("PUT", _) => new UpdateEmployeeBody("X", "x@labflow.test", null),
        (_, var p) when p.EndsWith("/role") => new { role = "Technician" },
        (_, var p) when p.EndsWith("/permissions") => new SetPermissionBody(Permissions.CanReopenAnalysis, true),
        _ => null
    };
}
