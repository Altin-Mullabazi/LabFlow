using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Api.Controllers.PatientPortal;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Api.LabProcessing;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.PatientPortal;
using Xunit;
using static LabFlow.Tests.Api.LabProcessing.LabFlowApiHost;

namespace LabFlow.Tests.Api.EndToEnd;

/// <summary>
/// The whole laboratory flow only through HTTP: the real composition root on PostgreSQL, real staff accounts and
/// patient tokens. Only SMS is fake, so the test can read the codes sent. Every value is new for the test (analysis
/// code, personal numbers, phones), so it does not depend on the other tests on the shared database.
/// The event handlers run in process right after the change is saved, before the response, so a status changed by
/// an event is already visible in the next request.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class FullLaboratoryFlowTests : IAsyncLifetime
{
    private const string ResultValue = "13.7";
    private const string ResultUnit = "g/dL";

    private readonly PostgreSqlFixture _db;
    private readonly FakeSmsSender _sms = new();
    private LabFlowApiHost _api = null!;

    public FullLaboratoryFlowTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    public async Task InitializeAsync() => _api = await Start(_db, _sms);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_request_goes_from_registration_to_a_report_the_patient_reads_in_the_portal()
    {
        // 1. Actors: real staff accounts, logged in through the API.
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var lab = await _api.NewStaff(EmployeeRole.LabEmployee);
        var t1 = await _api.NewStaff(EmployeeRole.Technician);
        var t2 = await _api.NewStaff(EmployeeRole.Technician);

        // 2. The administrator creates the analysis type.
        var typeCode = TestPatientPortal.NewCode();
        var typeName = "Hemoglobina " + typeCode;
        var typeResponse = await _api.Send("POST", "/api/analysis-types", admin.Token,
            new CreateAnalysisTypeBody(typeCode, typeName, "End-to-end test", "Blood", 30));
        Assert.Equal(HttpStatusCode.Created, typeResponse.StatusCode);
        var typeId = (await Read<CreateAnalysisTypeResponse>(typeResponse)).AnalysisTypeId;

        // 3. The lab employee registers the patient, changes the phone and verifies it with the code sent by SMS.
        var patient = await RegisterVerifiedPatient(lab);

        // 4. The lab employee creates the request: Registered, its analysis Requested.
        var requestId = await CreateRequest(lab, patient.Id, typeId);
        var request = await _api.Get<RequestDetail>($"/api/requests/{requestId}", lab.Token);
        Assert.Equal(patient.Id, request.PatientId);
        Assert.Equal("Registered", request.Status);
        var analysis = Assert.Single(request.Analyses);
        Assert.Equal(typeCode, analysis.Code);
        Assert.Equal("Requested", analysis.Status);
        var requestedAnalysisId = analysis.RequestedAnalysisId;

        // 5. The lab employee registers the sample and receives it; the request reflects it (SampleReceived handler).
        var sampleResponse = await _api.Send("POST", "/api/samples", lab.Token,
            new RegisterSampleBody(patient.Id, "Blood", DateTime.UtcNow.AddMinutes(-30)));
        Assert.Equal(HttpStatusCode.Created, sampleResponse.StatusCode);
        var sampleId = (await Read<RegisterSampleResponse>(sampleResponse)).SampleId;
        Assert.Equal("Collected", (await _api.Get<SampleDetail>($"/api/samples/{sampleId}", lab.Token)).Status);

        await Expect(HttpStatusCode.NoContent, "POST", $"/api/samples/{sampleId}/receive", lab.Token);
        var sample = await _api.Get<SampleDetail>($"/api/samples/{sampleId}", lab.Token);
        Assert.Equal("Received", sample.Status);
        Assert.Equal(patient.Id, sample.PatientId);
        await ExpectRequest(lab, requestId, "Registered", "SampleReceived");

        // 6. The lab employee assigns the analysis to T1; T1 starts it and sees it on the worklist.
        var assignResponse = await _api.Send("POST", "/api/analysis-processes", lab.Token,
            new AssignAnalysisBody(sampleId, requestedAnalysisId, t1.EmployeeId));
        Assert.Equal(HttpStatusCode.Created, assignResponse.StatusCode);
        var processId = (await Read<AssignAnalysisResponse>(assignResponse)).ProcessId;

        await Expect(HttpStatusCode.NoContent, "POST", $"/api/analysis-processes/{processId}/start", t1.Token);
        var worklist = await _api.Get<List<WorklistItem>>($"/api/employees/{t1.EmployeeId}/worklist", t1.Token);
        var item = Assert.Single(worklist, w => w.ProcessId == processId);
        Assert.Equal(sampleId, item.SampleId);
        Assert.Equal(requestedAnalysisId, item.RequestedAnalysisId);
        Assert.Equal("Processing", item.Status);
        Assert.Equal("Processing", (await _api.Get<SampleDetail>($"/api/samples/{sampleId}", lab.Token)).Status);
        await ExpectRequest(lab, requestId, "InProgress", "InProgress");

        // 7. T1 records the result; T1 cannot validate it (D8), T2 does; it leaves T2's pending list.
        var resultResponse = await _api.Send("POST", $"/api/analysis-processes/{processId}/result", t1.Token,
            new RecordResultBody(ResultValue, ResultUnit, "12.0-15.5", "Normal"));
        Assert.Equal(HttpStatusCode.Created, resultResponse.StatusCode);
        var resultId = (await Read<RecordResultResponse>(resultResponse)).ResultId;

        await Expect(HttpStatusCode.Forbidden, "POST", $"/api/results/{resultId}/validate", t1.Token);
        var pending = await _api.Get<List<PendingResultItem>>("/api/results/pending-validation?pageSize=100", t2.Token);
        var pendingItem = Assert.Single(pending, p => p.ResultId == resultId);
        Assert.Equal(ResultValue, pendingItem.Value);

        await Expect(HttpStatusCode.NoContent, "POST", $"/api/results/{resultId}/validate", t2.Token);
        pending = await _api.Get<List<PendingResultItem>>("/api/results/pending-validation?pageSize=100", t2.Token);
        Assert.DoesNotContain(pending, p => p.ResultId == resultId);
        await ExpectRequest(lab, requestId, "Completed", "Completed"); // ResultValidated handler

        // 8. The lab employee completes the sample; the request stays Completed.
        await Expect(HttpStatusCode.NoContent, "POST", $"/api/samples/{sampleId}/complete", lab.Token);
        Assert.Equal("Completed", (await _api.Get<SampleDetail>($"/api/samples/{sampleId}", lab.Token)).Status);
        await ExpectRequest(lab, requestId, "Completed", "Completed");

        // 9. The lab employee issues the report; the patient gets a notification SMS without medical details.
        var smsBefore = _sms.Sent.Count;
        var reportResponse = await _api.Send("POST", $"/api/requests/{requestId}/reports", lab.Token);
        Assert.Equal(HttpStatusCode.Created, reportResponse.StatusCode);
        var reportId = (await Read<IssueReportResponse>(reportResponse)).ReportId;
        Assert.True(reportId > 0);

        var notification = Assert.Single(_sms.Sent.Skip(smsBefore));
        Assert.Equal(patient.Phone, notification.To.Value);
        Assert.Equal(ReportIssuedHandler.NotificationText, notification.Message);
        Assert.DoesNotContain(ResultValue, notification.Message);
        Assert.DoesNotContain(typeCode, notification.Message);
        Assert.DoesNotMatch(@"\d", notification.Message);

        var reports = await _api.Get<List<ReportSummary>>($"/api/requests/{requestId}/reports", lab.Token);
        var report = Assert.Single(reports);
        Assert.Equal(reportId, report.ReportId);
        Assert.Equal("Issued", report.Status);
        Assert.Equal([resultId], report.ResultIds);

        // 10. The patient logs in to the portal with an SMS code and reads the report.
        var patientToken = await PortalLogin(patient);
        var myReports = await _api.Get<List<ReportSummary>>("/api/portal/reports", patientToken);
        var mine = Assert.Single(myReports);
        Assert.Equal(reportId, mine.ReportId);
        Assert.Equal(report.ReportNumber, mine.ReportNumber);

        var detail = await _api.Get<PortalReportDetail>($"/api/portal/reports/{reportId}", patientToken);
        Assert.Equal(report.ReportNumber, detail.ReportNumber);
        var line = Assert.Single(detail.Results);
        Assert.Equal(ResultValue, line.Value);
        Assert.Equal(ResultUnit, line.Unit);
        Assert.Equal(typeCode, line.AnalysisTypeCode);
        Assert.Equal(typeName, line.AnalysisTypeName);

        // 11. Security: another patient, a staff token on the portal, a patient token on staff endpoints, no token.
        var other = await RegisterVerifiedPatient(lab);
        var otherToken = await PortalLogin(other);
        await Expect(HttpStatusCode.NotFound, "GET", $"/api/portal/reports/{reportId}", otherToken);
        Assert.Empty(await _api.Get<List<ReportSummary>>("/api/portal/reports", otherToken));

        await Expect(HttpStatusCode.Unauthorized, "GET", "/api/portal/reports", lab.Token);
        await Expect(HttpStatusCode.Unauthorized, "GET", $"/api/portal/reports/{reportId}", lab.Token);
        await Expect(HttpStatusCode.Unauthorized, "GET", $"/api/samples/{sampleId}", patientToken);
        await Expect(HttpStatusCode.Unauthorized, "GET", $"/api/requests/{requestId}", patientToken);
        await Expect(HttpStatusCode.Unauthorized, "GET", "/api/portal/reports", null);
        await Expect(HttpStatusCode.Unauthorized, "GET", $"/api/samples/{sampleId}", null);

        // 12. A cancelled request cannot be reported; a second report for the same request is a conflict.
        var cancelledId = await CreateRequest(lab, patient.Id, typeId);
        await Expect(HttpStatusCode.NoContent, "POST", $"/api/requests/{cancelledId}/cancel", lab.Token);
        await ExpectRequest(lab, cancelledId, "Cancelled", null);
        await Expect(HttpStatusCode.UnprocessableEntity, "POST", $"/api/requests/{cancelledId}/reports", lab.Token);
        Assert.Empty(await _api.Get<List<ReportSummary>>($"/api/requests/{cancelledId}/reports", lab.Token));

        await Expect(HttpStatusCode.Conflict, "POST", $"/api/requests/{requestId}/reports", lab.Token);
        Assert.Single(await _api.Get<List<ReportSummary>>($"/api/requests/{requestId}/reports", lab.Token));
    }

    private sealed record TestPatient(int Id, string PersonalNumber, string Phone);

    /// <summary>
    /// Registers a patient with one phone, changes it to another and verifies the new one with the SMS code. Each
    /// patient gets phones of its own, so the SMS for one patient are told apart by number. Through HTTP alone the
    /// verification shows in the portal: before it a login code is not sent (202 without SMS), after it it is.
    /// </summary>
    private async Task<TestPatient> RegisterVerifiedPatient(Staff lab)
    {
        var personalNumber = TestPatientPortal.NewPersonalNumber();
        var registered = await _api.Send("POST", "/api/patients", lab.Token, new RegisterPatientBody(
            personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female, NewPhone(), null));
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var patientId = (await Read<RegisterPatientResponse>(registered)).PatientId;
        var found = await _api.Send("POST", "/api/patients/search", lab.Token, new FindPatientBody(personalNumber));
        Assert.Equal(patientId, (await Read<PatientInfo>(found)).PatientId);

        var newPhone = NewPhone();
        await Expect(HttpStatusCode.NoContent, "PUT", $"/api/patients/{patientId}/phone", lab.Token, new ChangePhoneBody(newPhone));

        var smsBefore = _sms.Sent.Count;
        await Expect(HttpStatusCode.Accepted, "POST", "/api/portal/otp", null, new RequestOtpBody(personalNumber));
        Assert.Equal(smsBefore, _sms.Sent.Count); // phone not verified yet: no login code

        await Expect(HttpStatusCode.NoContent, "POST", $"/api/patients/{patientId}/phone-code", lab.Token);
        var verification = Assert.Single(_sms.Sent.Skip(smsBefore));
        var phone = verification.To.Value; // normalized form of the new number
        Assert.EndsWith(newPhone.Replace(" ", "")[1..], phone);
        await Expect(HttpStatusCode.NoContent, "POST", $"/api/patients/{patientId}/phone-confirmation", lab.Token,
            new ConfirmPhoneBody(LastCodeSentTo(phone)));

        return new TestPatient(patientId, personalNumber, phone);
    }

    /// <summary>Logs the patient in to the portal with the code of the SMS sent to the patient's phone.</summary>
    private async Task<string> PortalLogin(TestPatient patient)
    {
        var requested = await _api.Send("POST", "/api/portal/otp", null, new RequestOtpBody(patient.PersonalNumber));
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);

        var verified = await _api.Send("POST", "/api/portal/otp/verify", null,
            new VerifyOtpBody(patient.PersonalNumber, LastCodeSentTo(patient.Phone)));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var token = await Read<AuthToken>(verified);
        Assert.True(token.ExpiresAtUtc > DateTime.UtcNow);
        return token.AccessToken;
    }

    private async Task<int> CreateRequest(Staff lab, int patientId, int typeId)
    {
        var response = await _api.Send("POST", "/api/requests", lab.Token,
            new CreateRequestBody(patientId, [new NewRequestedAnalysisBody(typeId, Priority.Routine)], "End-to-end test"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Read<CreateRequestResponse>(response)).RequestId;
    }

    /// <summary>The request status and, when given, the status of its only analysis.</summary>
    private async Task ExpectRequest(Staff lab, int requestId, string status, string? analysisStatus)
    {
        var request = await _api.Get<RequestDetail>($"/api/requests/{requestId}", lab.Token);
        Assert.Equal(status, request.Status);
        if (analysisStatus is not null)
        {
            Assert.Equal(analysisStatus, Assert.Single(request.Analyses).Status);
        }
    }

    private string LastCodeSentTo(string phone)
    {
        var message = _sms.Sent.Last(s => s.To.Value == phone).Message;
        var code = Regex.Match(message, @"\b\d{6}\b");
        Assert.True(code.Success, "The SMS has no 6-digit code.");
        return code.Value;
    }

    private async Task Expect(HttpStatusCode expected, string method, string path, string? token, object? body = null)
    {
        var response = await _api.Send(method, path, token, body);
        Assert.True(response.StatusCode == expected,
            $"{method} {path}: expected {(int)expected}, got {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>())!;

    /// <summary>A Kosovo mobile number that no other patient of this test has.</summary>
    private static string NewPhone() => $"044 {Random.Shared.Next(100, 1000)} {Random.Shared.Next(100, 1000)}";
}
