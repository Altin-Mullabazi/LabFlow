using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.Events;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;
using static LabFlow.Tests.Application.PatientPortal.TestRequests;

namespace LabFlow.Tests.Application.PatientPortal;

public class ReportServiceTests
{
    private const int PatientId = 42;
    private const int RequestId = 70;
    private const int Cbc = 701;
    private const int Glucose = 702;
    private const int CbcResult = 9001;
    private const int GlucoseResult = 9002;
    private const int LabEmployeeId = 30;

    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeReportRepository _reports;
    private readonly FakeAnalysisRequestRepository _requests;
    private readonly FakeAnalysisProgressQuery _progress = new();
    private readonly FakeResultQuery _results = new();
    private readonly FakeReportNumberGenerator _numbers;
    private readonly FakeEventPublisher _events;
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;
    private readonly FakePatientRepository _patients = new();
    private readonly FakeSmsSender _sms = new();
    private readonly FakeAnalysisTypeRepository _types = new();

    public ReportServiceTests()
    {
        _reports = new FakeReportRepository(_journal);
        _requests = new FakeAnalysisRequestRepository(_journal);
        _numbers = new FakeReportNumberGenerator(_journal);
        _events = new FakeEventPublisher(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _requests, _reports);
        _audit = new FakeAuditLog(_journal);
    }

    private ReportService Service(ICurrentUser user) =>
        new(_reports, _requests, _patients, _types, _progress, _results, _numbers, _sms, _events, _unitOfWork, new FixedClock(Now), user, _audit);

    private ReportService As(string role) => Service(FakeCurrentUser.Staff(LabEmployeeId, role));

    private ReportService AsLabEmployee() => As(Roles.LabEmployee);

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(PatientId),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        _ => FakeCurrentUser.Staff(LabEmployeeId, who)
    };

    private AnalysisRequest SeedRequest() =>
        _requests.Seed(AnalysisRequest.Create(PatientId, Now.AddDays(-1), "",
            [(11, Priority.Routine), (12, Priority.Urgent)]), RequestId, Cbc, Glucose);

    /// <summary>A completed request whose two analyses have validated results, as Lab Processing reports them.</summary>
    private AnalysisRequest SeedReportable()
    {
        var request = SeedRequest();
        request.ApplyProgress(Validated(Cbc, Glucose));
        SetValidated(Cbc, CbcResult);
        SetValidated(Glucose, GlucoseResult);
        return request;
    }

    private void SetValidated(int requestedAnalysisId, int resultId, DateTime? at = null)
    {
        _progress.Set(requestedAnalysisId, ProcessingProgress.ResultValidated, at ?? ValidatedAt);
        _results.Set(requestedAnalysisId, resultId, at ?? ValidatedAt);
    }

    private Report SeedReport(ReportStatus status, int id = 850, int requestId = RequestId)
    {
        var report = Report.CreateDraft($"RPT-2026-{id:D5}", requestId, [1, 2]);
        if (status != ReportStatus.Draft) report.Issue(Now.AddDays(-1), "reports/x");
        if (status == ReportStatus.Revoked) report.Revoke();
        report.ClearEvents();
        return _reports.Seed(report, id);
    }

    private void AssertNothingSavedOrPublished()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_events.Published);
        Assert.DoesNotContain("Add report", _journal.Entries);
    }

    // Authorization

    public static TheoryData<string, string> WrongCallers()
    {
        var data = new TheoryData<string, string>();
        foreach (var operation in new[] { "IssueReport", "RevokeReport", "GetRequestReports", "ResendReportNotification" })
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
    public async Task A_caller_without_the_role_is_forbidden_before_anything_is_read(string operation, string who)
    {
        var request = SeedReportable();
        var issued = SeedReport(ReportStatus.Issued, requestId: 71);
        var service = Service(User(who));

        Func<Task> call = operation switch
        {
            "IssueReport" => () => service.IssueReport(RequestId),
            "RevokeReport" => () => service.RevokeReport(issued.Id),
            "GetRequestReports" => () => service.GetRequestReports(RequestId),
            "ResendReportNotification" => () => service.ResendReportNotification(issued.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        await Assert.ThrowsAsync<ForbiddenException>(call);

        AssertNothingSavedOrPublished();
        Assert.Empty(_progress.Calls);
        Assert.Empty(_results.Calls);
        Assert.Equal(0, _numbers.Calls);
        Assert.False(request.TouchRequested);
        Assert.Empty(_sms.Sent);
        Assert.Equal(ReportStatus.Issued, issued.Status);
    }

    // IssueReport

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task IssueReport_issues_the_report_audits_it_and_publishes_ReportIssued_after_the_save(string role)
    {
        var request = SeedReportable();

        var id = await As(role).IssueReport(RequestId);

        var report = Assert.Single(_reports.Saved);
        Assert.Equal(report.Id, id);
        Assert.Equal(("RPT-2026-00001", RequestId, ReportStatus.Issued, (DateTime?)Now, "reports/RPT-2026-00001"),
            (report.ReportNumber, report.RequestId, report.Status, report.IssuedAt, report.DocumentLocation));
        Assert.Equal([CbcResult, GlucoseResult], report.ResultIds);
        Assert.True(request.TouchRequested);
        Assert.Equal(
            ["Number RPT-2026-00001", "Begin", "Add report", "SaveChanges", $"Audit Report.Issue {id}", "SaveChanges", "Commit",
             "Publish ReportIssued"],
            _journal.Entries);
        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(("Report.Issue", nameof(Report), (int?)id), (audit.Action, audit.EntityType, audit.EntityId));
        Assert.Equal(new ReportIssued("RPT-2026-00001", RequestId, Now), Assert.Single(_events.Published));
        Assert.Empty(report.DomainEvents);
    }

    [Fact]
    public async Task A_stale_InProgress_status_is_repaired_from_the_progress_and_the_report_is_issued()
    {
        var request = SeedRequest();
        request.ApplyProgress(Validated(Cbc)); // stored as InProgress: the second validation was missed
        Assert.Equal(RequestStatus.InProgress, request.Status);
        SetValidated(Cbc, CbcResult);
        SetValidated(Glucose, GlucoseResult);

        await AsLabEmployee().IssueReport(RequestId);

        Assert.Equal(RequestStatus.Completed, request.Status);
        Assert.Equal(ReportStatus.Issued, Assert.Single(_reports.Saved).Status);
    }

    [Fact]
    public async Task IssueReport_of_an_unknown_request_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().IssueReport(999));

        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task IssueReport_of_a_cancelled_request_is_a_DomainException_without_reading_the_progress()
    {
        var request = SeedRequest();
        request.Cancel();

        await Assert.ThrowsAsync<DomainException>(() => AsLabEmployee().IssueReport(RequestId));

        Assert.Empty(_progress.Calls);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task IssueReport_of_a_request_not_completed_after_the_refresh_is_a_DomainException()
    {
        var request = SeedRequest();
        SetValidated(Cbc, CbcResult);
        _progress.Set(Glucose, ProcessingProgress.Processing);

        await Assert.ThrowsAsync<DomainException>(() => AsLabEmployee().IssueReport(RequestId));

        Assert.Equal(RequestStatus.InProgress, request.Status);
        Assert.Equal(0, _numbers.Calls);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task IssueReport_when_a_report_is_already_issued_is_a_ConflictException_and_nothing_is_published()
    {
        SeedReportable();
        SeedReport(ReportStatus.Issued);

        var e = await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().IssueReport(RequestId));

        Assert.Contains("already has an issued report", e.Message);
        Assert.Single(_reports.Saved);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task After_a_revoked_report_a_new_one_can_be_issued()
    {
        SeedReportable();
        SeedReport(ReportStatus.Revoked);

        await AsLabEmployee().IssueReport(RequestId);

        Assert.Equal(ReportStatus.Issued, _reports.Saved.Single(r => r.Id != 850).Status);
    }

    [Fact]
    public async Task A_cancelled_analysis_is_ignored_when_collecting_the_results()
    {
        var request = SeedRequest();
        request.CancelItem(Glucose);
        SetValidated(Cbc, CbcResult);

        await AsLabEmployee().IssueReport(RequestId);

        Assert.Equal([CbcResult], Assert.Single(_reports.Saved).ResultIds);
        Assert.Equal([Cbc], Assert.Single(_results.Calls));
    }

    [Fact]
    public async Task A_missing_validated_result_is_a_ConflictException_listing_the_analysis()
    {
        SeedReportable();
        _results.Validated.Remove(Glucose);

        var e = await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().IssueReport(RequestId));

        Assert.Contains(Glucose.ToString(), e.Message);
        Assert.DoesNotContain(Cbc.ToString(), e.Message);
        Assert.Equal(0, _numbers.Calls);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task A_result_validated_before_the_reopening_is_a_ConflictException_even_with_a_Completed_request()
    {
        var request = SeedReportable();
        var reopenedAt = ValidatedAt.AddHours(1);
        request.Reopen(Cbc, reopenedAt);
        // The analysis is completed again (e.g. by an event), but the result Lab Processing returns is the old one.
        request.ApplyProgress(new Dictionary<int, ProgressInfo>
        {
            [Cbc] = new(AnalysisProgress.ResultValidated, reopenedAt.AddMinutes(1))
        });
        Assert.Equal(RequestStatus.Completed, request.Status);
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, reopenedAt.AddMinutes(1));
        _results.Set(Cbc, CbcResult, ValidatedAt);

        var e = await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().IssueReport(RequestId));

        Assert.Contains(Cbc.ToString(), e.Message);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task Nothing_is_published_when_the_save_fails()
    {
        SeedReportable();
        _unitOfWork.FailWith = new ConcurrencyException("changed");

        await Assert.ThrowsAsync<ConcurrencyException>(() => AsLabEmployee().IssueReport(RequestId));

        Assert.Empty(_events.Published);
        Assert.Empty(_audit.Entries);
        Assert.Contains("Rollback", _journal.Entries);
    }

    // RevokeReport

    [Fact]
    public async Task RevokeReport_revokes_an_issued_report_and_audits_it()
    {
        var report = SeedReport(ReportStatus.Issued);

        await AsLabEmployee().RevokeReport(report.Id);

        Assert.Equal(ReportStatus.Revoked, report.Status);
        Assert.Equal([1, 2], report.ResultIds);
        Assert.Equal([$"Audit Report.Revoke {report.Id}", "SaveChanges"], _journal.Entries);
        Assert.Equal(("Report.Revoke", nameof(Report), (int?)report.Id, (string?)null), Assert.Single(_audit.Entries));
        Assert.Empty(_events.Published);
    }

    [Theory]
    [InlineData(ReportStatus.Draft)]
    [InlineData(ReportStatus.Revoked)]
    public async Task RevokeReport_of_a_report_that_is_not_issued_is_a_DomainException(ReportStatus status)
    {
        var report = SeedReport(status);

        await Assert.ThrowsAsync<DomainException>(() => AsLabEmployee().RevokeReport(report.Id));

        Assert.Equal(status, report.Status);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task RevokeReport_of_an_unknown_report_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().RevokeReport(999));

        AssertNothingSavedOrPublished();
    }

    // GetRequestReports

    [Fact]
    public async Task GetRequestReports_lists_every_report_of_the_request_newest_first()
    {
        SeedRequest();
        SeedReport(ReportStatus.Revoked, id: 850);
        SeedReport(ReportStatus.Issued, id: 852);
        SeedReport(ReportStatus.Draft, id: 851);
        SeedReport(ReportStatus.Issued, id: 853, requestId: 71);

        var reports = await As(Roles.Administrator).GetRequestReports(RequestId);

        Assert.Equal([852, 851, 850], reports.Select(r => r.ReportId));
        Assert.Equal(
            new ReportSummary(852, "RPT-2026-00852", RequestId, "Issued", Now.AddDays(-1), "reports/x", reports[0].ResultIds),
            reports[0]);
        Assert.Equal([1, 2], reports[0].ResultIds);
        Assert.Equal(("Draft", (DateTime?)null, (string?)null), (reports[1].Status, reports[1].IssuedAt, reports[1].DocumentLocation));
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task GetRequestReports_of_an_unknown_request_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().GetRequestReports(999));
    }

    // ResendReportNotification

    private Report SeedIssuedReportOfPatient(bool phoneVerified)
    {
        SeedRequest();
        var patient = _patients.Seed(PatientId);
        if (phoneVerified) patient.VerifyPhone(Now.AddDays(-10));
        return SeedReport(ReportStatus.Issued);
    }

    [Fact]
    public async Task ResendReportNotification_sends_the_notification_to_the_patient_and_audits_it()
    {
        var report = SeedIssuedReportOfPatient(phoneVerified: true);

        await AsLabEmployee().ResendReportNotification(report.Id);

        var sms = Assert.Single(_sms.Sent);
        Assert.Equal((_patients.Saved.Single().Phone, ReportIssuedHandler.NotificationText), (sms.To, sms.Message));
        Assert.Equal(("Report.ResendNotification", nameof(Report), (int?)report.Id, (string?)null), Assert.Single(_audit.Entries));
        Assert.Equal([$"Audit Report.ResendNotification {report.Id}", "SaveChanges"], _journal.Entries);
        Assert.Equal(ReportStatus.Issued, report.Status);
    }

    [Fact]
    public async Task ResendReportNotification_of_an_unknown_report_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().ResendReportNotification(999));

        Assert.Empty(_sms.Sent);
        AssertNothingSavedOrPublished();
    }

    [Theory]
    [InlineData(ReportStatus.Revoked)]
    [InlineData(ReportStatus.Draft)]
    public async Task ResendReportNotification_of_a_report_that_is_not_issued_is_a_Conflict(ReportStatus status)
    {
        SeedIssuedReportOfPatient(phoneVerified: true);
        var report = SeedReport(status, id: 860);

        await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().ResendReportNotification(report.Id));

        Assert.Empty(_sms.Sent);
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task ResendReportNotification_with_an_unverified_phone_is_a_Conflict()
    {
        var report = SeedIssuedReportOfPatient(phoneVerified: false);

        var e = await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().ResendReportNotification(report.Id));

        Assert.Equal("The patient's phone is not verified.", e.Message);
        Assert.Empty(_sms.Sent);
        AssertNothingSavedOrPublished();
    }

    // Patient side: GetMyReports, GetMyReport

    private const int OtherPatientId = 99;
    private const int OtherRequestId = 71;

    private ReportService AsPatient(int patientId = PatientId) => Service(FakeCurrentUser.Patient(patientId));

    /// <summary>Request 70 of patient 42 with two validated results, and request 71 of patient 99.</summary>
    private void SeedPortal()
    {
        SeedReportable();
        _requests.Seed(AnalysisRequest.Create(OtherPatientId, Now.AddDays(-1), "", [(11, Priority.Routine)]), OtherRequestId, 711);
        _reports.PatientOfRequest = id => _requests.GetById(id).Result?.PatientId;
        _types.Seed(11, "CBC");
        _types.Seed(12, "GLU");
    }

    private Report SeedPortalReport(int id, ReportStatus status, int requestId = RequestId, int[]? resultIds = null, DateTime? issuedAt = null)
    {
        var report = Report.CreateDraft($"RPT-2026-{id:D5}", requestId, resultIds ?? [CbcResult, GlucoseResult]);
        if (status != ReportStatus.Draft) report.Issue(issuedAt ?? Now.AddDays(-1), $"reports/{id}");
        if (status == ReportStatus.Revoked) report.Revoke();
        report.ClearEvents();
        return _reports.Seed(report, id);
    }

    [Fact]
    public async Task GetMyReports_lists_only_the_patients_own_issued_reports_newest_first()
    {
        SeedPortal();
        SeedPortalReport(850, ReportStatus.Issued, issuedAt: Now.AddDays(-3));
        SeedPortalReport(851, ReportStatus.Revoked);
        SeedPortalReport(852, ReportStatus.Draft);
        SeedPortalReport(853, ReportStatus.Issued, issuedAt: Now.AddDays(-1));
        SeedPortalReport(854, ReportStatus.Issued, requestId: OtherRequestId, resultIds: [9100]);

        var reports = await AsPatient().GetMyReports();

        Assert.Equal([853, 850], reports.Select(r => r.ReportId));
        Assert.All(reports, r => Assert.Equal("Issued", r.Status));
        AssertNothingSavedOrPublished();
    }

    [Fact]
    public async Task GetMyReport_returns_the_results_with_analysis_names_and_no_Lab_Processing_ids()
    {
        SeedPortal();
        SeedPortalReport(850, ReportStatus.Issued);

        var detail = await AsPatient().GetMyReport(850);

        Assert.Equal((850, "RPT-2026-00850", Now.AddDays(-1)), (detail.ReportId, detail.ReportNumber, detail.IssuedAt));
        Assert.Equal(
            [
                new PortalReportResult("CBC", "Analysis CBC", "5.4", "mmol/L", "3.9-5.6", "Normal"),
                new PortalReportResult("GLU", "Analysis GLU", "5.4", "mmol/L", "3.9-5.6", "Normal")
            ],
            detail.Results);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData("another patient's")]
    [InlineData("revoked")]
    [InlineData("draft")]
    [InlineData("unknown")]
    public async Task GetMyReport_gives_the_identical_NotFound_for_reports_the_patient_may_not_see(string which)
    {
        SeedPortal();
        SeedPortalReport(850, ReportStatus.Issued, requestId: OtherRequestId, resultIds: [9100]);
        SeedPortalReport(851, ReportStatus.Revoked);
        SeedPortalReport(852, ReportStatus.Draft);
        var id = which switch { "another patient's" => 850, "revoked" => 851, "draft" => 852, _ => 999 };

        var e = await Assert.ThrowsAsync<NotFoundException>(() => AsPatient().GetMyReport(id));

        Assert.Equal($"Report {id} does not exist.", e.Message);
        Assert.Empty(_results.Calls);
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    [InlineData("Anonymous")]
    public async Task Staff_and_anonymous_callers_are_forbidden_on_the_patient_operations(string who)
    {
        SeedPortal();
        SeedPortalReport(850, ReportStatus.Issued);
        var service = who == "Anonymous" ? Service(FakeCurrentUser.Anonymous()) : As(who);

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetMyReports());
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetMyReport(850));
    }

    [Fact]
    public async Task A_patient_calling_IssueReport_is_forbidden()
    {
        SeedReportable();

        await Assert.ThrowsAsync<ForbiddenException>(() => AsPatient().IssueReport(RequestId));

        AssertNothingSavedOrPublished();
    }
}
