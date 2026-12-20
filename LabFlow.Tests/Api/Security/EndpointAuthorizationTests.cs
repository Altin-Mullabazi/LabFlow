using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.RegularExpressions;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Api.Controllers.PatientPortal;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Api.LabProcessing;
using LabFlow.Tests.Application.LabProcessing;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;
using static LabFlow.Tests.Api.LabProcessing.LabFlowApiHost;

namespace LabFlow.Tests.Api.Security;

/// <summary>
/// Every endpoint of the API against every staff role and every kind of token, over HTTP with the real composition
/// root on PostgreSQL. Roles are enforced in the services (StaffRoleGuard.Require), the Staff and Patient policies on
/// the controllers, so only a call through the whole pipeline shows the real answer. The matrix below was built from
/// the code (the guards of Application/*/Services and the [Authorize] attributes); the canary test fails when an
/// endpoint is added without a row, or when a row no longer matches the endpoint's attributes.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class EndpointAuthorizationTests : IAsyncLifetime
{
    /// <summary>An id that no row has, for calls whose outcome after authorization does not matter.</summary>
    private const int Missing = 999_999;

    private static readonly EmployeeRole[] AllRoles = [EmployeeRole.Administrator, EmployeeRole.LabEmployee, EmployeeRole.Technician];
    private static readonly EmployeeRole[] Admin = [EmployeeRole.Administrator];
    private static readonly EmployeeRole[] LabOrAdmin = [EmployeeRole.LabEmployee, EmployeeRole.Administrator];
    private static readonly EmployeeRole[] LabOrTechnician = [EmployeeRole.LabEmployee, EmployeeRole.Technician];
    private static readonly EmployeeRole[] Lab = [EmployeeRole.LabEmployee];
    private static readonly EmployeeRole[] Technician = [EmployeeRole.Technician];

    /// <summary>What an authorized call may answer when its ids are made up or its data is minimal.</summary>
    private static readonly HttpStatusCode[] AuthorizedOutcomes =
    [
        HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.Accepted, HttpStatusCode.NoContent,
        HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity
    ];

    private readonly PostgreSqlFixture _db;
    private readonly FakeSmsSender _sms = new();
    private LabFlowApiHost _api = null!;

    public EndpointAuthorizationTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    public async Task InitializeAsync() => _api = await Start(_db, _sms);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private enum Access
    {
        Staff,
        Patient,
        Anonymous
    }

    /// <summary>The actors of the matrix: one token per role and one patient token, shared by every row.</summary>
    private sealed record Actors(Staff Administrator, Staff LabEmployee, Staff Technician, string PatientToken,
        TestPatient FreshPatient)
    {
        public Staff Of(EmployeeRole role) => role switch
        {
            EmployeeRole.Administrator => Administrator,
            EmployeeRole.LabEmployee => LabEmployee,
            _ => Technician
        };
    }

    /// <param name="Template">The verb and route template exactly as on the controller, e.g. "POST api/samples".</param>
    /// <param name="Allowed">The staff roles allowed; empty for patient and anonymous endpoints.</param>
    /// <param name="Path">The path to call, given the actors and the caller's employee id (0 without a staff token).</param>
    /// <param name="Body">The body, valid enough to pass model validation; evaluated at the time of the call.</param>
    private sealed record Row(
        string Template,
        Access Access,
        EmployeeRole[] Allowed,
        Func<Actors, int, string> Path,
        Func<Actors, object?>? Body = null)
    {
        public string Method => Template[..Template.IndexOf(' ')];

        public override string ToString() => Template;
    }

    private static Row Staff(string template, EmployeeRole[] allowed, string path, Func<Actors, object?>? body = null) =>
        new(template, Access.Staff, allowed, (_, _) => path, body);

    /// <summary>The matrix: endpoint → allowed roles, read from the code.</summary>
    private static readonly Row[] Matrix =
    [
        // Analysis processes (AnalysisProcessService): assign/cancel LabEmployee+Administrator, start Technician,
        // worklist all three (a technician only their own, so each caller asks for their own).
        Staff("POST api/analysis-processes", LabOrAdmin, "/api/analysis-processes",
            _ => new AssignAnalysisBody(Missing, Missing, Missing)),
        Staff("POST api/analysis-processes/{id:int}/start", Technician, $"/api/analysis-processes/{Missing}/start"),
        Staff("POST api/analysis-processes/{id:int}/cancel", LabOrAdmin, $"/api/analysis-processes/{Missing}/cancel"),
        Staff("POST api/analysis-processes/{id:int}/result", Technician, $"/api/analysis-processes/{Missing}/result",
            _ => new RecordResultBody("1", null, null, null)),
        new("GET api/employees/{employeeId:int}/worklist", Access.Staff, AllRoles,
            (_, caller) => $"/api/employees/{(caller == 0 ? Missing : caller)}/worklist"),

        // Employees (EmployeeService): Administrator only, except the caller's own profile (every role) and the list
        // of active technicians (LabEmployee and Administrator, who assign analyses).
        Staff("GET api/employees/me", AllRoles, "/api/employees/me"),
        Staff("GET api/employees/technicians", LabOrAdmin, "/api/employees/technicians"),
        Staff("POST api/employees", Admin, "/api/employees", _ => new CreateEmployeeBody(
            TestEmployees.NewPersonalNumber(), "Matrix Employee", TestEmployees.NewEmail(), EmployeeRole.Technician, null)),
        Staff("GET api/employees", Admin, "/api/employees"),
        Staff("GET api/employees/{id:int}", Admin, $"/api/employees/{Missing}"),
        Staff("PUT api/employees/{id:int}", Admin, $"/api/employees/{Missing}",
            _ => new UpdateEmployeeBody("Matrix Employee", TestEmployees.NewEmail(), null)),
        Staff("POST api/employees/{id:int}/role", Admin, $"/api/employees/{Missing}/role",
            _ => new ChangeRoleBody(EmployeeRole.Technician)),
        Staff("POST api/employees/{id:int}/permissions", Admin, $"/api/employees/{Missing}/permissions",
            _ => new SetPermissionBody(Permissions.CanReopenAnalysis, true)),
        Staff("POST api/employees/{id:int}/deactivate", Admin, $"/api/employees/{Missing}/deactivate"),
        Staff("POST api/employees/{id:int}/activate", Admin, $"/api/employees/{Missing}/activate"),

        // Results (ResultService): Technician only.
        Staff("POST api/results/{id:int}/validate", Technician, $"/api/results/{Missing}/validate"),
        Staff("POST api/results/{id:int}/reject", Technician, $"/api/results/{Missing}/reject"),
        Staff("GET api/results/pending-validation", Technician, "/api/results/pending-validation"),

        // Samples (SampleService, AnalysisProcessService.ListProcessesBySample).
        Staff("POST api/samples", LabOrTechnician, "/api/samples",
            _ => new RegisterSampleBody(Missing, "Blood", DateTime.UtcNow.AddHours(-1))),
        Staff("GET api/samples/by-barcode/{barcode}", AllRoles, "/api/samples/by-barcode/S-0000-000000"),
        Staff("GET api/samples/{id:int}", AllRoles, $"/api/samples/{Missing}"),
        Staff("GET api/samples/{id:int}/processes", AllRoles, $"/api/samples/{Missing}/processes"),
        Staff("POST api/samples/{id:int}/receive", LabOrTechnician, $"/api/samples/{Missing}/receive"),
        Staff("POST api/samples/{id:int}/complete", Lab, $"/api/samples/{Missing}/complete"),
        Staff("POST api/samples/{id:int}/cancel", Lab, $"/api/samples/{Missing}/cancel"),

        // Requests (AnalysisRequestService): LabEmployee+Administrator. Reopen also needs the Administrator role or
        // the permission CanReopenAnalysis, so here only the Administrator; the permission has a test of its own.
        Staff("POST api/requests", LabOrAdmin, "/api/requests",
            _ => new CreateRequestBody(Missing, [new NewRequestedAnalysisBody(Missing, Priority.Routine)], null)),
        Staff("POST api/requests/{id:int}/cancel", LabOrAdmin, $"/api/requests/{Missing}/cancel"),
        Staff("POST api/requests/{id:int}/recalculate", LabOrAdmin, $"/api/requests/{Missing}/recalculate"),
        Staff("GET api/requests/{id:int}", LabOrAdmin, $"/api/requests/{Missing}"),
        Staff("GET api/patients/{patientId:int}/requests", LabOrAdmin, $"/api/patients/{Missing}/requests"),
        Staff("POST api/requested-analyses/{id:int}/cancel", LabOrAdmin, $"/api/requested-analyses/{Missing}/cancel"),
        Staff("POST api/requested-analyses/{id:int}/reopen", Admin, $"/api/requested-analyses/{Missing}/reopen",
            _ => new ReopenRequestedAnalysisBody("Matrix check")),

        // Analysis types (AnalysisTypeService): read all three, change Administrator only.
        Staff("GET api/analysis-types", AllRoles, "/api/analysis-types"),
        Staff("POST api/analysis-types", Admin, "/api/analysis-types",
            _ => new CreateAnalysisTypeBody(TestPatientPortal.NewCode(), "Matrix type", "Matrix", "Blood", 30)),
        Staff("PUT api/analysis-types/{id:int}", Admin, $"/api/analysis-types/{Missing}",
            _ => new UpdateAnalysisTypeBody("Matrix type", "Matrix", "Blood", 30)),

        // Patients (PatientService): manage LabEmployee+Administrator, search all three.
        Staff("POST api/patients", LabOrAdmin, "/api/patients", _ => new RegisterPatientBody(
            TestPatientPortal.NewPersonalNumber(), "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female, "044 123 456", null)),
        Staff("POST api/patients/search", AllRoles, "/api/patients/search", _ => new FindPatientBody("0000000000")),
        Staff("PUT api/patients/{id:int}/phone", LabOrAdmin, $"/api/patients/{Missing}/phone",
            _ => new ChangePhoneBody("044 123 456")),
        Staff("POST api/patients/{id:int}/phone-code", LabOrAdmin, $"/api/patients/{Missing}/phone-code"),
        Staff("POST api/patients/{id:int}/phone-confirmation", LabOrAdmin, $"/api/patients/{Missing}/phone-confirmation",
            _ => new ConfirmPhoneBody("123456")),

        // Reports (ReportService): LabEmployee+Administrator.
        Staff("POST api/requests/{id:int}/reports", LabOrAdmin, $"/api/requests/{Missing}/reports"),
        Staff("GET api/requests/{id:int}/reports", LabOrAdmin, $"/api/requests/{Missing}/reports"),
        Staff("POST api/reports/{id:int}/revoke", LabOrAdmin, $"/api/reports/{Missing}/revoke"),
        Staff("POST api/reports/{id:int}/resend-notification", LabOrAdmin, $"/api/reports/{Missing}/resend-notification"),

        // Staff accounts (StaffAuthController): login anonymous, change-password any staff member. The wrong current
        // password keeps the account as it is (400).
        new("POST api/staff/auth/login", Access.Anonymous, [], (_, _) => "/api/staff/auth/login",
            a => new StaffLoginRequest(a.LabEmployee.Email, Password)),
        Staff("POST api/staff/auth/change-password", AllRoles, "/api/staff/auth/change-password",
            _ => new ChangePasswordRequest("Wrong-Pass-9", "New-Correct-Pass-9")),

        // Portal (PortalController): the code is anonymous, the reports need a patient token. The code row runs
        // first and sends a code to a patient who never asked for one; the verify row uses it.
        new("POST api/portal/otp", Access.Anonymous, [], (_, _) => "/api/portal/otp",
            a => new RequestOtpBody(a.FreshPatient.PersonalNumber)),
        new("POST api/portal/otp/verify", Access.Anonymous, [], (_, _) => "/api/portal/otp/verify",
            a => new VerifyOtpBody(a.FreshPatient.PersonalNumber, a.FreshPatient.LastCode())),
        new("GET api/portal/reports", Access.Patient, [], (_, _) => "/api/portal/reports"),
        new("GET api/portal/reports/{id:int}", Access.Patient, [], (_, _) => $"/api/portal/reports/{Missing}"),
        new("GET api/portal/requests", Access.Patient, [], (_, _) => "/api/portal/requests"),
    ];

    [Fact]
    public void Every_endpoint_of_the_api_is_in_the_matrix_with_the_access_of_its_attributes()
    {
        var endpoints = typeof(SamplesController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()
                    .SelectMany(a => a.HttpMethods.Select(verb => (
                        Template: $"{verb} {Combine(t.GetCustomAttribute<RouteAttribute>()?.Template, a.Template)}",
                        Access: AccessOf(t, m))))))
            .ToList();

        var inMatrix = Matrix.ToDictionary(r => r.Template, r => r.Access);
        var missing = endpoints.Where(e => !inMatrix.ContainsKey(e.Template)).Select(e => e.Template).ToList();
        var stale = inMatrix.Keys.Except(endpoints.Select(e => e.Template)).ToList();
        var wrongAccess = endpoints
            .Where(e => inMatrix.TryGetValue(e.Template, out var access) && access != e.Access)
            .Select(e => $"{e.Template}: attributes say {e.Access?.ToString() ?? "no authorization"}, matrix says {inMatrix[e.Template]}")
            .ToList();

        Assert.True(missing.Count == 0, "Endpoints without an authorization row: " + string.Join("; ", missing));
        Assert.True(stale.Count == 0, "Rows without an endpoint: " + string.Join("; ", stale));
        Assert.True(wrongAccess.Count == 0, string.Join("; ", wrongAccess));
        Assert.Equal(Matrix.Length, Matrix.Select(r => r.Template).Distinct().Count());
    }

    [Fact]
    public async Task Every_endpoint_answers_each_role_and_kind_of_token_as_the_matrix_says()
    {
        var actors = await NewActors();
        var failures = new List<string>();

        foreach (var row in Matrix)
        {
            switch (row.Access)
            {
                case Access.Staff:
                    foreach (var role in AllRoles)
                    {
                        var staff = actors.Of(role);
                        var response = await Call(row, actors, staff.Token, staff.EmployeeId);
                        if (row.Allowed.Contains(role))
                        {
                            ExpectOneOf(failures, row, role.ToString(), response, AuthorizedOutcomes);
                        }
                        else
                        {
                            await ExpectForbiddenProblem(failures, row, role.ToString(), response);
                        }
                    }

                    ExpectOneOf(failures, row, "no token", await Call(row, actors, null, 0), [HttpStatusCode.Unauthorized]);
                    ExpectOneOf(failures, row, "patient token", await Call(row, actors, actors.PatientToken, 0),
                        [HttpStatusCode.Unauthorized]);
                    break;

                case Access.Patient:
                    foreach (var role in AllRoles)
                    {
                        var staff = actors.Of(role);
                        ExpectOneOf(failures, row, $"{role} token", await Call(row, actors, staff.Token, staff.EmployeeId),
                            [HttpStatusCode.Unauthorized]);
                    }

                    ExpectOneOf(failures, row, "no token", await Call(row, actors, null, 0), [HttpStatusCode.Unauthorized]);
                    ExpectOneOf(failures, row, "patient token", await Call(row, actors, actors.PatientToken, 0),
                        [HttpStatusCode.OK, HttpStatusCode.NotFound]);
                    break;

                case Access.Anonymous:
                    ExpectOneOf(failures, row, "no token", await Call(row, actors, null, 0),
                        [HttpStatusCode.OK, HttpStatusCode.Accepted]);
                    break;
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} authorization failures:\n" + string.Join("\n", failures));
    }

    [Fact]
    public async Task A_denied_call_changes_nothing_even_when_it_would_succeed_for_an_allowed_role()
    {
        var lab = await _api.NewStaff(EmployeeRole.LabEmployee);
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var t1 = await _api.NewStaff(EmployeeRole.Technician);
        var t2 = await _api.NewStaff(EmployeeRole.Technician);
        var flow = await StartedAnalysis(admin, lab, t1);

        // Create employee: denied for LabEmployee and Technician, no employee with that email.
        var email = TestEmployees.NewEmail();
        var employee = new CreateEmployeeBody(TestEmployees.NewPersonalNumber(), "Denied Employee", email, EmployeeRole.Technician, null);
        foreach (var caller in new[] { lab, t1 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send("POST", "/api/employees", caller.Token, employee)).StatusCode);
        }

        Assert.Equal(0, await Count("SELECT count(*) FROM employee WHERE email = @p", email));
        Assert.Equal(HttpStatusCode.Created, (await _api.Send("POST", "/api/employees", admin.Token, employee)).StatusCode);
        Assert.Equal(1, await Count("SELECT count(*) FROM employee WHERE email = @p", email));

        // Record result on a started process: denied for LabEmployee and Administrator, no result row.
        var result = new RecordResultBody("13.7", "g/dL", null, null);
        foreach (var caller in new[] { lab, admin })
        {
            Assert.Equal(HttpStatusCode.Forbidden,
                (await _api.Send("POST", $"/api/analysis-processes/{flow.ProcessId}/result", caller.Token, result)).StatusCode);
        }

        Assert.Equal(0, await Count("SELECT count(*) FROM result WHERE analysis_process_id = @p", flow.ProcessId));
        var recorded = await _api.Send("POST", $"/api/analysis-processes/{flow.ProcessId}/result", t1.Token, result);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        Assert.Equal(1, await Count("SELECT count(*) FROM result WHERE analysis_process_id = @p", flow.ProcessId));
        var resultId = (await recorded.Content.ReadFromJsonAsync<RecordResultResponse>())!.ResultId;
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/results/{resultId}/validate", t2.Token)).StatusCode);

        // Issue report on a completed request: denied for a Technician, no report row.
        Assert.Equal("Completed", (await _api.Get<RequestDetail>($"/api/requests/{flow.RequestId}", lab.Token)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send("POST", $"/api/requests/{flow.RequestId}/reports", t1.Token)).StatusCode);
        Assert.Equal(0, await Count("SELECT count(*) FROM report WHERE request_id = @p", flow.RequestId));
        Assert.Equal(HttpStatusCode.Created, (await _api.Send("POST", $"/api/requests/{flow.RequestId}/reports", lab.Token)).StatusCode);
        Assert.Equal(1, await Count("SELECT count(*) FROM report WHERE request_id = @p", flow.RequestId));
    }

    [Fact]
    public async Task An_expired_token_and_a_token_signed_with_another_key_are_401()
    {
        var lab = await _api.NewStaff(EmployeeRole.LabEmployee);
        Assert.Equal(HttpStatusCode.OK, (await _api.Send("GET", "/api/analysis-types", lab.Token)).StatusCode);

        var expired = new StaffTokenService(
                Options.Create(new StaffTokenOptions { Key = JwtKey }), new FixedClock(DateTime.UtcNow.AddHours(-2)))
            .CreateToken(lab.EmployeeId);
        Assert.True(expired.ExpiresAtUtc < DateTime.UtcNow);
        var foreignKey = new StaffTokenService(
                Options.Create(new StaffTokenOptions { Key = "another-signing-key-0123456789-abcdefghij" }), new FixedClock(DateTime.UtcNow))
            .CreateToken(lab.EmployeeId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Send("GET", "/api/analysis-types", expired.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Send("GET", "/api/analysis-types", foreignKey.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Reopen_needs_the_Administrator_role_or_the_permission_CanReopenAnalysis()
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var lab = await _api.NewStaff(EmployeeRole.LabEmployee);
        var reopen = $"/api/requested-analyses/{Missing}/reopen";
        var body = new ReopenRequestedAnalysisBody("Permission check");

        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send("POST", reopen, lab.Token, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Send("POST", reopen, admin.Token, body)).StatusCode); // no permission needed

        await SetReopenPermission(admin, lab, granted: true);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Send("POST", reopen, lab.Token, body)).StatusCode); // same token

        await SetReopenPermission(admin, lab, granted: false);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Send("POST", reopen, lab.Token, body)).StatusCode);
    }

    [Fact]
    public async Task A_patient_sees_only_own_reports_and_the_code_request_answers_the_same_for_any_number()
    {
        var lab = await _api.NewStaff(EmployeeRole.LabEmployee);
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var t1 = await _api.NewStaff(EmployeeRole.Technician);
        var t2 = await _api.NewStaff(EmployeeRole.Technician);
        var flow = await StartedAnalysis(admin, lab, t1);
        var recorded = await _api.Send("POST", $"/api/analysis-processes/{flow.ProcessId}/result", t1.Token,
            new RecordResultBody("13.7", "g/dL", null, null));
        var resultId = (await recorded.Content.ReadFromJsonAsync<RecordResultResponse>())!.ResultId;
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/results/{resultId}/validate", t2.Token)).StatusCode);
        var issued = await _api.Send("POST", $"/api/requests/{flow.RequestId}/reports", lab.Token);
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var reportId = (await issued.Content.ReadFromJsonAsync<IssueReportResponse>())!.ReportId;

        var owner = await PortalLogin(flow.Patient);
        Assert.Equal(HttpStatusCode.OK, (await _api.Send("GET", $"/api/portal/reports/{reportId}", owner)).StatusCode);

        // Another patient gets the same answer as for a report that does not exist.
        var other = await PortalLogin(await RegisterVerifiedPatient(lab));
        var foreign = await _api.Send("GET", $"/api/portal/reports/{reportId}", other);
        var absent = await _api.Send("GET", $"/api/portal/reports/{Missing}", other);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        var foreignProblem = await Problem(foreign);
        var absentProblem = await Problem(absent);
        Assert.Equal(absentProblem.Title, foreignProblem.Title);
        Assert.Equal(absentProblem.Type, foreignProblem.Type);
        Assert.Equal(absentProblem.Detail!.Replace(Missing.ToString(), "{id}"), foreignProblem.Detail!.Replace(reportId.ToString(), "{id}"));
        Assert.Empty((await _api.Get<List<ReportSummary>>("/api/portal/reports", other)));

        // The code request: a known number with a verified phone and an unknown number get the same empty 202.
        var fresh = await RegisterVerifiedPatient(lab);
        var smsBefore = _sms.Sent.Count;
        var known = await _api.Send("POST", "/api/portal/otp", null, new RequestOtpBody(fresh.PersonalNumber));
        var unknown = await _api.Send("POST", "/api/portal/otp", null, new RequestOtpBody(TestPatientPortal.NewPersonalNumber()));
        foreach (var response in new[] { known, unknown })
        {
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsStringAsync());
            Assert.Equal(0, response.Content.Headers.ContentLength ?? 0);
        }

        Assert.Equal(fresh.Phone, Assert.Single(_sms.Sent.Skip(smsBefore)).To.Value); // only the known number got a code
    }

    // ---- actors and data -----------------------------------------------------------------------------------------

    private sealed record TestPatient(int Id, string PersonalNumber, string Phone, FakeSmsSender Sms)
    {
        /// <summary>The 6-digit code of the last SMS sent to this patient's phone.</summary>
        public string LastCode()
        {
            var message = Sms.Sent.Last(s => s.To.Value == Phone).Message;
            var code = Regex.Match(message, @"\b\d{6}\b");
            Assert.True(code.Success, "The SMS has no 6-digit code.");
            return code.Value;
        }
    }

    private sealed record Flow(TestPatient Patient, int RequestId, int SampleId, int ProcessId);

    private async Task<Actors> NewActors()
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var lab = await _api.NewStaff(EmployeeRole.LabEmployee);
        var technician = await _api.NewStaff(EmployeeRole.Technician);
        var patientToken = await PortalLogin(await RegisterVerifiedPatient(lab));
        return new Actors(admin, lab, technician, patientToken, await RegisterVerifiedPatient(lab));
    }

    /// <summary>A verified patient with a request for one Blood analysis, its sample received and the analysis
    /// assigned to and started by <paramref name="technician"/>.</summary>
    private async Task<Flow> StartedAnalysis(Staff admin, Staff lab, Staff technician)
    {
        var type = await _api.Send("POST", "/api/analysis-types", admin.Token,
            new CreateAnalysisTypeBody(TestPatientPortal.NewCode(), "Authorization type", "Authorization", "Blood", 30));
        Assert.Equal(HttpStatusCode.Created, type.StatusCode);
        var typeId = (await type.Content.ReadFromJsonAsync<CreateAnalysisTypeResponse>())!.AnalysisTypeId;

        var patient = await RegisterVerifiedPatient(lab);
        var request = await _api.Send("POST", "/api/requests", lab.Token,
            new CreateRequestBody(patient.Id, [new NewRequestedAnalysisBody(typeId, Priority.Routine)], null));
        Assert.Equal(HttpStatusCode.Created, request.StatusCode);
        var requestId = (await request.Content.ReadFromJsonAsync<CreateRequestResponse>())!.RequestId;
        var requestedAnalysisId = (await _api.Get<RequestDetail>($"/api/requests/{requestId}", lab.Token))
            .Analyses.Single().RequestedAnalysisId;

        var sample = await _api.Send("POST", "/api/samples", lab.Token,
            new RegisterSampleBody(patient.Id, "Blood", DateTime.UtcNow.AddMinutes(-30)));
        Assert.Equal(HttpStatusCode.Created, sample.StatusCode);
        var sampleId = (await sample.Content.ReadFromJsonAsync<RegisterSampleResponse>())!.SampleId;
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/samples/{sampleId}/receive", lab.Token)).StatusCode);

        var assigned = await _api.Send("POST", "/api/analysis-processes", lab.Token,
            new AssignAnalysisBody(sampleId, requestedAnalysisId, technician.EmployeeId));
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var processId = (await assigned.Content.ReadFromJsonAsync<AssignAnalysisResponse>())!.ProcessId;
        Assert.Equal(HttpStatusCode.NoContent,
            (await _api.Send("POST", $"/api/analysis-processes/{processId}/start", technician.Token)).StatusCode);

        return new Flow(patient, requestId, sampleId, processId);
    }

    /// <summary>Registers a patient and verifies the phone with the code sent by SMS; each patient has its own phone.</summary>
    private async Task<TestPatient> RegisterVerifiedPatient(Staff lab)
    {
        var personalNumber = TestPatientPortal.NewPersonalNumber();
        var registered = await _api.Send("POST", "/api/patients", lab.Token, new RegisterPatientBody(
            personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female, NewPhone(), null));
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var patientId = (await registered.Content.ReadFromJsonAsync<RegisterPatientResponse>())!.PatientId;

        var smsBefore = _sms.Sent.Count;
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/patients/{patientId}/phone-code", lab.Token)).StatusCode);
        var patient = new TestPatient(patientId, personalNumber, Assert.Single(_sms.Sent.Skip(smsBefore)).To.Value, _sms);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/patients/{patientId}/phone-confirmation",
            lab.Token, new ConfirmPhoneBody(patient.LastCode()))).StatusCode);
        return patient;
    }

    private async Task<string> PortalLogin(TestPatient patient)
    {
        Assert.Equal(HttpStatusCode.Accepted,
            (await _api.Send("POST", "/api/portal/otp", null, new RequestOtpBody(patient.PersonalNumber))).StatusCode);
        var verified = await _api.Send("POST", "/api/portal/otp/verify", null,
            new VerifyOtpBody(patient.PersonalNumber, patient.LastCode()));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        return (await verified.Content.ReadFromJsonAsync<AuthToken>())!.AccessToken;
    }

    private async Task SetReopenPermission(Staff admin, Staff employee, bool granted)
    {
        var response = await _api.Send("POST", $"/api/employees/{employee.EmployeeId}/permissions", admin.Token,
            new SetPermissionBody(Permissions.CanReopenAnalysis, granted));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static string NewPhone() => $"044 {Random.Shared.Next(100, 1000)} {Random.Shared.Next(100, 1000)}";

    // ---- calls and checks ----------------------------------------------------------------------------------------

    private Task<HttpResponseMessage> Call(Row row, Actors actors, string? token, int callerEmployeeId) =>
        _api.Send(row.Method, row.Path(actors, callerEmployeeId), token, row.Body?.Invoke(actors));

    private static void ExpectOneOf(List<string> failures, Row row, string caller, HttpResponseMessage response,
        HttpStatusCode[] expected)
    {
        if (!expected.Contains(response.StatusCode))
        {
            failures.Add($"{row} as {caller}: got {(int)response.StatusCode}, expected {string.Join("/", expected.Select(s => (int)s))}");
        }
    }

    /// <summary>Exactly 403 as ProblemDetails, with no exception or stack trace in it.</summary>
    private static async Task ExpectForbiddenProblem(List<string> failures, Row row, string caller, HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.Forbidden)
        {
            failures.Add($"{row} as {caller} (not allowed): got {(int)response.StatusCode}, expected 403");
            return;
        }

        var body = await response.Content.ReadAsStringAsync();
        var problem = await Problem(response);
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json"
            || problem.Status != 403
            || problem.Title != "Forbidden"
            || body.Contains("Exception", StringComparison.Ordinal)
            || body.Contains(" at ", StringComparison.Ordinal))
        {
            failures.Add($"{row} as {caller}: the 403 is not a plain ProblemDetails: {body}");
        }
    }

    private async Task<long> Count(string sql, object value)
    {
        await using var connection = new NpgsqlConnection(_db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("p", value);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    // ---- reflection for the canary -------------------------------------------------------------------------------

    private static string Combine(string? prefix, string? template) =>
        string.IsNullOrEmpty(prefix) ? template ?? "" : string.IsNullOrEmpty(template) ? prefix : $"{prefix}/{template}";

    /// <summary>The access the attributes give: AllowAnonymous, the Patient scheme, or the Staff policy; null if none.</summary>
    private static Access? AccessOf(Type controller, MethodInfo method)
    {
        if (method.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
        {
            return Access.Anonymous;
        }

        var authorize = method.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(controller.GetCustomAttributes<AuthorizeAttribute>())
            .ToList();
        if (authorize.Any(a => a.AuthenticationSchemes?.Split(',').Contains(PatientSecurity.Scheme) == true
                               && a.Policy == PatientPolicies.Patient))
        {
            return Access.Patient;
        }

        return authorize.Any(a => a.Policy == StaffPolicies.Staff) ? Access.Staff : null;
    }
}
