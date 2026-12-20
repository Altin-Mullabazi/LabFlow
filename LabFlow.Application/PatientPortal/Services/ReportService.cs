using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.Shared;

namespace LabFlow.Application.PatientPortal.Services;

/// <summary>
/// Issuing, revoking and listing reports and resending their notification by laboratory staff, and reading issued
/// reports by the patient (DDD 1.4, 1.10, 1.11, 1.12). Every operation checks the caller first: the staff role, or that
/// the caller is a logged-in patient. Changes are saved through <see cref="IUnitOfWork"/> with their audit
/// row; domain events are published only after the change is saved, never inside the transaction. Lab Processing is read only through
/// <see cref="IAnalysisProgressQuery"/> and <see cref="IResultQuery"/> (rule M2).
/// </summary>
public sealed class ReportService
{
    private static readonly string[] ManageRoles = [Roles.LabEmployee, Roles.Administrator];

    private readonly IReportRepository _reports;
    private readonly IAnalysisRequestRepository _requests;
    private readonly IPatientRepository _patients;
    private readonly IAnalysisTypeRepository _analysisTypes;
    private readonly IAnalysisProgressQuery _progress;
    private readonly IResultQuery _results;
    private readonly IReportNumberGenerator _numbers;
    private readonly ISmsSender _sms;
    private readonly IEventPublisher _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public ReportService(
        IReportRepository reports,
        IAnalysisRequestRepository requests,
        IPatientRepository patients,
        IAnalysisTypeRepository analysisTypes,
        IAnalysisProgressQuery progress,
        IResultQuery results,
        IReportNumberGenerator numbers,
        ISmsSender sms,
        IEventPublisher events,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _reports = reports;
        _requests = requests;
        _patients = patients;
        _analysisTypes = analysisTypes;
        _progress = progress;
        _results = results;
        _numbers = numbers;
        _sms = sms;
        _events = events;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>
    /// Issues the report of a completed request with the validated results of its active analyses (DDD 1.10).
    /// The request is loaded first and Lab Processing is read after it, so a stale status is repaired from current
    /// progress. The request is touched, so that a reopen saved in parallel fails with a concurrency conflict; the
    /// filtered unique index (one Issued report per request) is the last guarantee.
    /// </summary>
    /// <returns>The id of the new report.</returns>
    public async Task<int> IssueReport(int requestId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var request = await _requests.GetById(requestId)
            ?? throw new NotFoundException($"Request {requestId} does not exist.");
        if (request.Status == RequestStatus.Cancelled)
        {
            throw new DomainException($"Request {requestId} is cancelled; it cannot be reported.");
        }

        await RequestStatusRefresher.Refresh(request, _progress);
        request.EnsureCanBeReported();

        if (await _reports.HasIssuedForRequest(requestId))
        {
            throw new ConflictException($"Request {requestId} already has an issued report; revoke it before issuing a new one.");
        }

        var active = request.Items.Where(i => i.IsActive).ToList();
        var results = await _results.GetValidatedResults(request.ActiveItemIds);
        var missing = active
            .Where(a => !results.TryGetValue(a.Id, out var r) || (a.ReopenedAt is { } reopened && r.ValidatedAt <= reopened))
            .Select(a => a.Id)
            .ToList();
        if (missing.Count > 0)
        {
            throw new ConflictException(
                $"These analyses have no validated result after their last reopening: {string.Join(", ", missing)}.");
        }

        request.Touch();
        var now = _clock.UtcNow;
        var number = await _numbers.Next(now.Year);
        var report = Report.CreateDraft(number, requestId, active.Select(a => results[a.Id].ResultId));
        report.Issue(now, $"reports/{number}");

        await _unitOfWork.InTransaction(async () =>
        {
            await _reports.Add(report);
            await _unitOfWork.SaveChanges(); // checks the request version and assigns the id used by the audit row
            _audit.Record("Report.Issue", nameof(Report), report.Id, $"Request {requestId}, report {number}");
            await _unitOfWork.SaveChanges();
        });

        // Saved: now the events can be published (never inside the transaction).
        var events = report.DomainEvents.ToList();
        report.ClearEvents();
        foreach (var e in events)
        {
            await _events.Publish(e);
        }

        return report.Id;
    }

    /// <summary>Revokes an issued report; the results it refers to are not touched.</summary>
    public async Task RevokeReport(int reportId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var report = await _reports.GetById(reportId)
            ?? throw new NotFoundException($"Report {reportId} does not exist.");
        report.Revoke();
        _audit.Record("Report.Revoke", nameof(Report), report.Id);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>
    /// Sends the "report ready" SMS of an issued report again, e.g. when the first one was lost (DDD 1.11). The message
    /// is queued before the audit row is saved; the text never contains results.
    /// </summary>
    public async Task ResendReportNotification(int reportId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var report = await _reports.GetById(reportId)
            ?? throw new NotFoundException($"Report {reportId} does not exist.");
        if (report.Status != ReportStatus.Issued)
        {
            throw new ConflictException($"Report {reportId} is not issued; its notification cannot be sent.");
        }

        var request = await _requests.GetById(report.RequestId)
            ?? throw new NotFoundException($"Request {report.RequestId} does not exist.");
        var patient = await _patients.GetById(request.PatientId)
            ?? throw new NotFoundException($"Patient {request.PatientId} does not exist.");
        if (!patient.IsPhoneVerified)
        {
            throw new ConflictException("The patient's phone is not verified.");
        }

        await _sms.Send(patient.Phone, ReportIssuedHandler.NotificationText);
        _audit.Record("Report.ResendNotification", nameof(Report), report.Id);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>The logged-in patient's issued reports, newest first.</summary>
    public async Task<IReadOnlyList<ReportSummary>> GetMyReports()
    {
        var patientId = PatientGuard.Require(_currentUser);

        var reports = await _reports.ListIssuedByPatient(patientId);
        return reports.Select(Summary).ToList();
    }

    /// <summary>
    /// One issued report of the logged-in patient with its results. A report that does not exist, is not issued or
    /// belongs to someone else gives the same <see cref="NotFoundException"/>, so other patients' reports cannot be probed.
    /// </summary>
    public async Task<PortalReportDetail> GetMyReport(int reportId)
    {
        var patientId = PatientGuard.Require(_currentUser);
        var notFound = new NotFoundException($"Report {reportId} does not exist.");

        var report = await _reports.GetById(reportId);
        if (report is not { Status: ReportStatus.Issued })
        {
            throw notFound;
        }

        var request = await _requests.GetById(report.RequestId);
        if (request is null || request.PatientId != patientId)
        {
            throw notFound;
        }

        var results = await _results.GetResults(report.ResultIds);
        var typeOfItem = request.Items.ToDictionary(i => i.Id, i => i.AnalysisTypeId);
        var types = (await _analysisTypes.GetByIds(typeOfItem.Values.Distinct())).ToDictionary(t => t.Id);

        return new PortalReportDetail(report.Id, report.ReportNumber, report.IssuedAt!.Value, results.Select(r =>
        {
            var type = types[typeOfItem[r.RequestedAnalysisId]];
            return new PortalReportResult(type.Code, type.Name, r.Value, r.Unit, r.NormalRange, r.Interpretation);
        }).ToList());
    }

    /// <summary>All reports of the request, in any status, newest first.</summary>
    public async Task<IReadOnlyList<ReportSummary>> GetRequestReports(int requestId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        if (await _requests.GetById(requestId) is null)
        {
            throw new NotFoundException($"Request {requestId} does not exist.");
        }

        var reports = await _reports.ListByRequest(requestId);
        return reports.Select(Summary).ToList();
    }

    private static ReportSummary Summary(Report r) =>
        new(r.Id, r.ReportNumber, r.RequestId, r.Status.ToString(), r.IssuedAt, r.DocumentLocation, r.ResultIds);
}
