using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.Shared;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;
using static LabFlow.Tests.Application.PatientPortal.TestRequests;

namespace LabFlow.Tests.Application.PatientPortal;

public class AnalysisRequestServiceTests
{
    private const int PatientId = 42;
    private const int TypeCbc = 11;
    private const int TypeGlucose = 12;
    private const int RequestId = 70;
    private const int Cbc = 701;
    private const int Glucose = 702;
    private const int LabEmployeeId = 30;
    private const string Reason = "Instrument calibration was wrong";

    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeAnalysisRequestRepository _requests;
    private readonly FakeAnalysisTypeRepository _types = new();
    private readonly FakeReportRepository _reports = new();
    private readonly FakePatientRepository _patients = new();
    private readonly FakeAnalysisProgressQuery _progress = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;

    public AnalysisRequestServiceTests()
    {
        _requests = new FakeAnalysisRequestRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _requests);
        _audit = new FakeAuditLog(_journal);

        _patients.Seed(PatientId);
        _types.Seed(TypeCbc, "CBC", "Blood");
        _types.Seed(TypeGlucose, "GLU", "Serum");
    }

    private AnalysisRequestService Service(ICurrentUser user) =>
        new(_requests, _types, _reports, _patients, _progress, _unitOfWork, new FixedClock(Now), user, _audit);

    private AnalysisRequestService As(string role) => Service(FakeCurrentUser.Staff(LabEmployeeId, role));

    private AnalysisRequestService AsLabEmployee() => As(Roles.LabEmployee);

    private AnalysisRequestService AsAdministrator() => As(Roles.Administrator);

    /// <summary>A registered request with a CBC (<see cref="Cbc"/>) and a glucose (<see cref="Glucose"/>) analysis.</summary>
    private AnalysisRequest SeedRequest(string? notes = "fasting")
    {
        var request = AnalysisRequest.Create(PatientId, Now.AddDays(-1), notes,
            [(TypeCbc, Priority.Routine), (TypeGlucose, Priority.Urgent)]);
        return _requests.Seed(request, RequestId, Cbc, Glucose);
    }

    private AnalysisRequest SeedCompletedRequest()
    {
        var request = SeedRequest();
        request.ApplyProgress(Validated(Cbc, Glucose));
        Assert.Equal(RequestStatus.Completed, request.Status);
        return request;
    }

    private static RequestedAnalysis Item(AnalysisRequest request, int id) => request.Items.Single(i => i.Id == id);

    private void AssertNothingSaved()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.DoesNotContain("Add", _journal.Entries);
    }

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(PatientId),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        _ => FakeCurrentUser.Staff(LabEmployeeId, who)
    };

    // Authorization: the role check comes first in every operation.

    public static TheoryData<string, string> WrongCallers()
    {
        var data = new TheoryData<string, string>();
        string[] operations = ["CreateRequest", "CancelRequest", "CancelRequestedAnalysis", "ReopenRequestedAnalysis",
            "RecalculateRequestStatus", "GetRequest", "ListRequestsByPatient"];
        foreach (var operation in operations)
        {
            foreach (var who in new[] { Roles.Technician, "Patient", "Anonymous" })
            {
                data.Add(operation, who);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(WrongCallers))]
    public async Task A_caller_without_the_role_is_forbidden_and_nothing_is_saved_or_audited(string operation, string who)
    {
        var request = SeedCompletedRequest();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, Now);
        var service = Service(User(who));

        Func<Task> call = operation switch
        {
            "CreateRequest" => () => service.CreateRequest(PatientId, [new NewRequestedAnalysis(TypeCbc, Priority.Routine)], null),
            "CancelRequest" => () => service.CancelRequest(RequestId),
            "CancelRequestedAnalysis" => () => service.CancelRequestedAnalysis(Cbc),
            "ReopenRequestedAnalysis" => () => service.ReopenRequestedAnalysis(Cbc, Reason),
            "RecalculateRequestStatus" => () => service.RecalculateRequestStatus(RequestId),
            "GetRequest" => () => service.GetRequest(RequestId),
            "ListRequestsByPatient" => () => service.ListRequestsByPatient(PatientId, false, 1, 20),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        await Assert.ThrowsAsync<ForbiddenException>(call);

        AssertNothingSaved();
        Assert.Empty(_progress.Calls);
        Assert.Equal(RequestStatus.Completed, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Completed, i.Status));
    }

    [Fact]
    public async Task The_role_check_comes_before_the_existence_check()
    {
        var technician = As(Roles.Technician);

        await Assert.ThrowsAsync<ForbiddenException>(() => technician.CancelRequest(999));
        await Assert.ThrowsAsync<ForbiddenException>(() => technician.GetRequest(999));
        await Assert.ThrowsAsync<ForbiddenException>(() => technician.ListRequestsByPatient(999, false, 0, 0));
        await Assert.ThrowsAsync<ForbiddenException>(() => technician.CreateRequest(999, [], null));
    }

    // CreateRequest

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task CreateRequest_registers_the_request_and_audits_it_in_one_transaction(string role)
    {
        var id = await As(role).CreateRequest(PatientId,
            [new NewRequestedAnalysis(TypeCbc, Priority.Routine), new NewRequestedAnalysis(TypeGlucose, Priority.Urgent)],
            "fasting");

        var request = Assert.Single(_requests.Saved);
        Assert.Equal(request.Id, id);
        Assert.Equal((PatientId, Now, RequestStatus.Registered, "fasting"),
            (request.PatientId, request.RequestDate, request.Status, request.ClinicalNotes));
        Assert.Equal([(TypeCbc, Priority.Routine), (TypeGlucose, Priority.Urgent)],
            request.Items.Select(i => (i.AnalysisTypeId, i.Priority)));
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Requested, i.Status));
        Assert.Equal(["Begin", "Add", "SaveChanges", $"Audit Request.Create {id}", "SaveChanges", "Commit"], _journal.Entries);
        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(("Request.Create", nameof(AnalysisRequest), (int?)id), (audit.Action, audit.EntityType, audit.EntityId));
        Assert.DoesNotContain("fasting", audit.Details);
        Assert.DoesNotContain(PatientId.ToString(), audit.Details);
        Assert.Single(_types.GetByIdsCalls);
    }

    [Fact]
    public async Task CreateRequest_turns_null_clinical_notes_into_an_empty_string()
    {
        await AsLabEmployee().CreateRequest(PatientId, [new NewRequestedAnalysis(TypeCbc, Priority.Routine)], null);

        Assert.Equal("", Assert.Single(_requests.Saved).ClinicalNotes);
    }

    [Fact]
    public async Task CreateRequest_for_an_unknown_patient_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            AsLabEmployee().CreateRequest(999, [new NewRequestedAnalysis(TypeCbc, Priority.Routine)], null));

        AssertNothingSaved();
    }

    [Fact]
    public async Task CreateRequest_with_unknown_analysis_types_is_NotFound_naming_them()
    {
        var e = await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().CreateRequest(PatientId,
            [new NewRequestedAnalysis(14, Priority.Routine), new NewRequestedAnalysis(TypeCbc, Priority.Routine),
             new NewRequestedAnalysis(13, Priority.Urgent)], null));

        Assert.Contains("13, 14", e.Message);
        AssertNothingSaved();
    }

    [Fact]
    public async Task CreateRequest_without_analyses_is_a_ValidationException()
    {
        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().CreateRequest(PatientId, [], null));
        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().CreateRequest(PatientId, null!, null));

        AssertNothingSaved();
    }

    [Fact]
    public async Task CreateRequest_with_an_unknown_priority_is_refused_by_the_domain()
    {
        await Assert.ThrowsAsync<DomainException>(() =>
            AsLabEmployee().CreateRequest(PatientId, [new NewRequestedAnalysis(TypeCbc, (Priority)99)], null));

        AssertNothingSaved();
    }

    // CancelRequest

    [Fact]
    public async Task CancelRequest_cancels_the_request_and_audits_it_before_saving()
    {
        var request = SeedRequest();

        await AsLabEmployee().CancelRequest(RequestId);

        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Cancelled, i.Status));
        Assert.Equal([$"Audit Request.Cancel {RequestId}", "SaveChanges"], _journal.Entries);
        Assert.Equal(nameof(AnalysisRequest), Assert.Single(_audit.Entries).EntityType);
    }

    [Fact]
    public async Task CancelRequest_of_an_unknown_request_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().CancelRequest(999));

        AssertNothingSaved();
    }

    [Fact]
    public async Task CancelRequest_of_a_completed_request_is_refused_by_the_domain()
    {
        var request = SeedCompletedRequest();

        await Assert.ThrowsAsync<DomainException>(() => AsAdministrator().CancelRequest(RequestId));

        Assert.Equal(RequestStatus.Completed, request.Status);
        AssertNothingSaved();
    }

    // CancelRequestedAnalysis

    [Fact]
    public async Task CancelRequestedAnalysis_cancels_one_analysis_and_audits_it()
    {
        var request = SeedRequest();

        await AsLabEmployee().CancelRequestedAnalysis(Glucose);

        Assert.Equal(RequestedAnalysisStatus.Cancelled, Item(request, Glucose).Status);
        Assert.Equal(RequestedAnalysisStatus.Requested, Item(request, Cbc).Status);
        Assert.Equal(RequestStatus.Registered, request.Status);
        Assert.Equal([$"Audit RequestedAnalysis.Cancel {Glucose}", "SaveChanges"], _journal.Entries);
        Assert.Equal(("RequestedAnalysis.Cancel", nameof(RequestedAnalysis), (int?)Glucose, $"Request {RequestId}"),
            Assert.Single(_audit.Entries));
    }

    [Fact]
    public async Task CancelRequestedAnalysis_of_an_unknown_analysis_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().CancelRequestedAnalysis(999));

        AssertNothingSaved();
    }

    [Fact]
    public async Task CancelRequestedAnalysis_of_a_completed_analysis_is_refused_by_the_domain()
    {
        var request = SeedCompletedRequest();

        await Assert.ThrowsAsync<DomainException>(() => AsLabEmployee().CancelRequestedAnalysis(Cbc));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        AssertNothingSaved();
    }

    // ReopenRequestedAnalysis

    [Fact]
    public async Task An_Administrator_reopens_a_completed_analysis_with_the_reason_in_the_audit_row()
    {
        var request = SeedCompletedRequest();

        await AsAdministrator().ReopenRequestedAnalysis(Cbc, "  " + Reason + "  ");

        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Cbc).Status);
        Assert.Equal(Now, Item(request, Cbc).ReopenedAt);
        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Glucose).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
        Assert.Equal([$"Audit RequestedAnalysis.Reopen {Cbc}", "SaveChanges"], _journal.Entries);
        Assert.Equal(("RequestedAnalysis.Reopen", nameof(RequestedAnalysis), (int?)Cbc, Reason), Assert.Single(_audit.Entries));
    }

    [Fact]
    public async Task A_LabEmployee_without_the_permission_cannot_reopen()
    {
        var request = SeedCompletedRequest();

        await Assert.ThrowsAsync<ForbiddenException>(() => AsLabEmployee().ReopenRequestedAnalysis(Cbc, Reason));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        AssertNothingSaved();
    }

    [Fact]
    public async Task A_LabEmployee_with_the_permission_reopens()
    {
        var request = SeedCompletedRequest();
        var service = Service(new FakePermittedStaff(LabEmployeeId, Roles.LabEmployee, Permissions.CanReopenAnalysis));

        await service.ReopenRequestedAnalysis(Cbc, Reason);

        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Cbc).Status);
        Assert.Equal("RequestedAnalysis.Reopen", Assert.Single(_audit.Entries).Action);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task A_Technician_with_the_permission_is_still_stopped_by_the_role_check()
    {
        var request = SeedCompletedRequest();
        var service = Service(new FakePermittedStaff(LabEmployeeId, Roles.Technician, Permissions.CanReopenAnalysis));

        await Assert.ThrowsAsync<ForbiddenException>(() => service.ReopenRequestedAnalysis(Cbc, Reason));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        AssertNothingSaved();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Reopen_requires_a_reason(string? reason)
    {
        var request = SeedCompletedRequest();

        await Assert.ThrowsAsync<ValidationException>(() => AsAdministrator().ReopenRequestedAnalysis(Cbc, reason!));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Reopen_refuses_a_reason_over_500_characters_after_trimming()
    {
        var request = SeedCompletedRequest();

        await Assert.ThrowsAsync<ValidationException>(() =>
            AsAdministrator().ReopenRequestedAnalysis(Cbc, new string('r', AnalysisRequestService.ReopenReasonMaxLength + 1)));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        AssertNothingSaved();

        // Exactly 500 characters once the surrounding spaces are trimmed is accepted.
        var longest = new string('r', AnalysisRequestService.ReopenReasonMaxLength);
        await AsAdministrator().ReopenRequestedAnalysis(Cbc, "  " + longest + "  ");
        Assert.Equal(longest, Assert.Single(_audit.Entries).Details);
    }

    [Fact]
    public async Task Reopen_after_a_report_was_issued_is_a_ConflictException()
    {
        var request = SeedCompletedRequest();
        _reports.IssuedForRequests.Add(RequestId);

        await Assert.ThrowsAsync<ConflictException>(() => AsAdministrator().ReopenRequestedAnalysis(Cbc, Reason));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        Assert.Equal(RequestStatus.Completed, request.Status);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Reopen_of_an_analysis_that_is_not_completed_is_refused_by_the_domain()
    {
        var request = SeedRequest();

        await Assert.ThrowsAsync<DomainException>(() => AsAdministrator().ReopenRequestedAnalysis(Cbc, Reason));

        Assert.Equal(RequestedAnalysisStatus.Requested, Item(request, Cbc).Status);
        Assert.Null(Item(request, Cbc).ReopenedAt);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Reopen_of_an_unknown_analysis_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdministrator().ReopenRequestedAnalysis(999, Reason));

        AssertNothingSaved();
    }

    [Fact]
    public async Task The_reopen_reason_is_stored_only_in_the_audit_details()
    {
        var request = SeedCompletedRequest();

        await AsAdministrator().ReopenRequestedAnalysis(Cbc, Reason);

        Assert.Equal(Reason, Assert.Single(_audit.Entries).Details);
        Assert.Equal("fasting", request.ClinicalNotes);
        var strings = new object[] { request }.Concat(request.Items)
            .SelectMany(o => o.GetType().GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.GetValue(o)));
        Assert.DoesNotContain(Reason, strings);
    }

    // RecalculateRequestStatus

    [Fact]
    public async Task RecalculateRequestStatus_repairs_a_stale_status_without_an_audit_row()
    {
        var request = SeedRequest();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);
        _progress.Set(Glucose, ProcessingProgress.Processing);

        await AsLabEmployee().RecalculateRequestStatus(RequestId);

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Glucose).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
        Assert.Equal(["SaveChanges"], _journal.Entries);
        Assert.Empty(_audit.Entries);

        _progress.Set(Glucose, ProcessingProgress.ResultValidated, ValidatedAt);
        await AsAdministrator().RecalculateRequestStatus(RequestId);

        Assert.Equal(RequestStatus.Completed, request.Status);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task RecalculateRequestStatus_is_idempotent()
    {
        var request = SeedRequest();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);

        await AsLabEmployee().RecalculateRequestStatus(RequestId);
        var after = (request.Status, request.Items.Select(i => i.Status).ToList());
        await AsLabEmployee().RecalculateRequestStatus(RequestId);

        Assert.Equal(after.Status, request.Status);
        Assert.Equal(after.Item2, request.Items.Select(i => i.Status));
        Assert.Equal((RequestStatus.InProgress, RequestedAnalysisStatus.Completed), (request.Status, Item(request, Cbc).Status));
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task A_Technician_cannot_recalculate_and_nothing_changes()
    {
        var request = SeedRequest();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);

        await Assert.ThrowsAsync<ForbiddenException>(() => As(Roles.Technician).RecalculateRequestStatus(RequestId));

        Assert.Equal(RequestStatus.Registered, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Requested, i.Status));
        Assert.Empty(_progress.Calls);
        AssertNothingSaved();
    }

    [Fact]
    public async Task RecalculateRequestStatus_of_an_unknown_request_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().RecalculateRequestStatus(999));

        AssertNothingSaved();
    }

    // GetRequest

    [Fact]
    public async Task GetRequest_returns_the_request_with_its_analysis_types_read_in_one_call()
    {
        var request = SeedRequest();
        request.CancelItem(Glucose);

        var detail = await AsLabEmployee().GetRequest(RequestId);

        Assert.Equal(
            new RequestDetail(RequestId, PatientId, Now.AddDays(-1), "Registered", "fasting", detail.Analyses),
            detail);
        Assert.Equal(
            [
                new RequestedAnalysisDetail(Cbc, "CBC", "Analysis CBC", "Blood", "Routine", "Requested"),
                new RequestedAnalysisDetail(Glucose, "GLU", "Analysis GLU", "Serum", "Urgent", "Cancelled")
            ],
            detail.Analyses);
        Assert.Equal([TypeCbc, TypeGlucose], Assert.Single(_types.GetByIdsCalls).Order());
        AssertNothingSaved();
    }

    [Fact]
    public async Task A_Technician_cannot_read_a_request()
    {
        SeedRequest();

        await Assert.ThrowsAsync<ForbiddenException>(() => As(Roles.Technician).GetRequest(RequestId));

        Assert.Empty(_types.GetByIdsCalls);
    }

    [Fact]
    public async Task GetRequest_of_an_unknown_request_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().GetRequest(999));
    }

    // ListRequestsByPatient

    [Fact]
    public async Task ListRequestsByPatient_returns_summaries_of_the_page()
    {
        var request = SeedRequest();
        request.CancelItem(Glucose);

        var page = await AsAdministrator().ListRequestsByPatient(PatientId, onlyOpen: true, page: 1, pageSize: 100);

        var summary = Assert.Single(page);
        Assert.Equal((RequestId, Now.AddDays(-1), "Registered"), (summary.RequestId, summary.RequestDate, summary.Status));
        Assert.Equal([new RequestedAnalysisSummary(Cbc, "Requested"), new RequestedAnalysisSummary(Glucose, "Cancelled")],
            summary.Analyses);
        Assert.Equal((PatientId, true, 1, 100), Assert.Single(_requests.ListByPatientCalls));
        AssertNothingSaved();
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task ListRequestsByPatient_validates_the_paging(int page, int pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            AsLabEmployee().ListRequestsByPatient(PatientId, false, page, pageSize));

        Assert.Empty(_requests.ListByPatientCalls);
    }

    [Fact]
    public async Task ListRequestsByPatient_of_an_unknown_patient_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().ListRequestsByPatient(999, false, 1, 20));

        Assert.Empty(_requests.ListByPatientCalls);
    }

    // GetMyRequests: the logged-in patient's own requests for the portal.

    private const int OtherPatientId = 43;

    private AnalysisRequestService AsPatient(int patientId = PatientId) => Service(FakeCurrentUser.Patient(patientId));

    private AnalysisRequest SeedRequestOf(int patientId, DateTime requestDate, int id, params int[] typeIds)
    {
        var request = AnalysisRequest.Create(patientId, requestDate, "private notes",
            typeIds.Select(t => (t, Priority.Urgent)));
        return _requests.Seed(request, id, typeIds.Select((_, i) => id * 10 + i).ToArray());
    }

    [Fact]
    public async Task GetMyRequests_returns_only_the_requests_of_the_logged_in_patient()
    {
        SeedRequestOf(PatientId, Now.AddDays(-1), 80, TypeCbc);
        SeedRequestOf(OtherPatientId, Now.AddDays(-1), 81, TypeGlucose);

        var requests = await AsPatient().GetMyRequests();

        Assert.Equal(80, Assert.Single(requests).RequestId);
        Assert.Equal((PatientId, false, 1, AnalysisRequestService.MaxPageSize), Assert.Single(_requests.ListByPatientCalls));
    }

    [Fact]
    public async Task GetMyRequests_returns_the_type_and_status_of_each_analysis_including_a_cancelled_one()
    {
        var request = SeedRequest();
        request.CancelItem(Glucose);

        var summary = Assert.Single(await AsPatient().GetMyRequests());

        Assert.Equal((RequestId, Now.AddDays(-1), "Registered"), (summary.RequestId, summary.RequestDate, summary.Status));
        Assert.Equal(
            [
                new PortalRequestedAnalysis("CBC", "Analysis CBC", "Requested"),
                new PortalRequestedAnalysis("GLU", "Analysis GLU", "Cancelled")
            ],
            summary.Analyses);
        AssertNothingSaved();
    }

    [Fact]
    public async Task GetMyRequests_reads_the_analysis_types_of_all_requests_in_one_call()
    {
        SeedRequestOf(PatientId, Now.AddDays(-2), 80, TypeCbc);
        SeedRequestOf(PatientId, Now.AddDays(-1), 81, TypeGlucose, TypeCbc);

        await AsPatient().GetMyRequests();

        Assert.Equal([TypeCbc, TypeGlucose], Assert.Single(_types.GetByIdsCalls).Order());
    }

    [Fact]
    public async Task GetMyRequests_returns_the_newest_first()
    {
        SeedRequestOf(PatientId, Now.AddDays(-3), 80, TypeCbc);
        SeedRequestOf(PatientId, Now.AddDays(-1), 81, TypeCbc);
        SeedRequestOf(PatientId, Now.AddDays(-1), 82, TypeCbc);
        SeedRequestOf(PatientId, Now.AddDays(-2), 83, TypeCbc);

        var requests = await AsPatient().GetMyRequests();

        Assert.Equal([82, 81, 83, 80], requests.Select(r => r.RequestId));
    }

    [Fact]
    public async Task GetMyRequests_of_a_patient_without_requests_is_empty()
    {
        SeedRequestOf(OtherPatientId, Now.AddDays(-1), 81, TypeCbc);

        Assert.Empty(await AsPatient().GetMyRequests());
        Assert.Empty(_types.GetByIdsCalls);
    }

    [Fact]
    public async Task GetMyRequests_shows_a_missing_analysis_type_as_a_question_mark()
    {
        SeedRequestOf(PatientId, Now.AddDays(-1), 80, 999);

        var analysis = Assert.Single(Assert.Single(await AsPatient().GetMyRequests()).Analyses);

        Assert.Equal(new PortalRequestedAnalysis("?", "?", "Requested"), analysis);
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    [InlineData(Roles.Technician)]
    public async Task GetMyRequests_is_Forbidden_for_staff(string role)
    {
        SeedRequest();

        await Assert.ThrowsAsync<ForbiddenException>(() => As(role).GetMyRequests());
        Assert.Empty(_requests.ListByPatientCalls);
    }

    [Fact]
    public async Task GetMyRequests_without_a_logged_in_user_is_Forbidden()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(FakeCurrentUser.Anonymous()).GetMyRequests());
        Assert.Empty(_requests.ListByPatientCalls);
    }

    [Fact]
    public void The_portal_request_DTOs_have_no_priority_clinical_notes_reopening_or_internal_ids()
    {
        Assert.Equal(["RequestId", "RequestDate", "Status", "Analyses"],
            typeof(PortalRequestSummary).GetProperties().Select(p => p.Name));
        Assert.Equal(["AnalysisTypeCode", "AnalysisTypeName", "Status"],
            typeof(PortalRequestedAnalysis).GetProperties().Select(p => p.Name));
    }
}
