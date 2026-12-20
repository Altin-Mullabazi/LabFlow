using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Services;

/// <summary>
/// Registration, cancellation, reopening and reading of analysis requests by laboratory staff (DDD 1.4, 1.10, 1.11),
/// and reading of the logged-in patient's own requests for the portal (<see cref="GetMyRequests"/>).
/// Every operation checks the caller first: staff operations their role, GetMyRequests a patient token. Changes are saved through <see cref="IUnitOfWork"/>, each with its
/// audit row in the same save. Processing progress is read only through <see cref="IAnalysisProgressQuery"/>
/// (rule M2). This service publishes no events.
/// </summary>
public sealed class AnalysisRequestService
{
    public const int ReopenReasonMaxLength = 500;
    public const int MaxPageSize = 100;

    private static readonly string[] ManageRoles = [Roles.LabEmployee, Roles.Administrator];

    private readonly IAnalysisRequestRepository _requests;
    private readonly IAnalysisTypeRepository _analysisTypes;
    private readonly IReportRepository _reports;
    private readonly IPatientRepository _patients;
    private readonly IAnalysisProgressQuery _progress;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public AnalysisRequestService(
        IAnalysisRequestRepository requests,
        IAnalysisTypeRepository analysisTypes,
        IReportRepository reports,
        IPatientRepository patients,
        IAnalysisProgressQuery progress,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _requests = requests;
        _analysisTypes = analysisTypes;
        _reports = reports;
        _patients = patients;
        _progress = progress;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>Registers a request of an existing patient for existing analysis types.</summary>
    /// <returns>The id of the new request.</returns>
    public async Task<int> CreateRequest(int patientId, IReadOnlyList<NewRequestedAnalysis> items, string? clinicalNotes)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        if (items is null || items.Count == 0)
        {
            throw new ValidationException("A request must contain at least one analysis.");
        }

        if (await _patients.GetById(patientId) is null)
        {
            throw new NotFoundException($"Patient {patientId} does not exist.");
        }

        var typeIds = items.Select(i => i.AnalysisTypeId).Distinct().ToList();
        var found = (await _analysisTypes.GetByIds(typeIds)).Select(t => t.Id).ToHashSet();
        var missing = typeIds.Where(id => !found.Contains(id)).Order().ToList();
        if (missing.Count > 0)
        {
            throw new NotFoundException($"Analysis types do not exist: {string.Join(", ", missing)}.");
        }

        var request = AnalysisRequest.Create(
            patientId, _clock.UtcNow, clinicalNotes, items.Select(i => (i.AnalysisTypeId, i.Priority)));

        await _unitOfWork.InTransaction(async () =>
        {
            await _requests.Add(request);
            await _unitOfWork.SaveChanges(); // assigns the id used by the audit row
            _audit.Record("Request.Create", nameof(AnalysisRequest), request.Id, $"{request.Items.Count} analyses");
            await _unitOfWork.SaveChanges();
        });

        return request.Id;
    }

    public async Task CancelRequest(int requestId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var request = await RequireRequest(requestId);
        request.Cancel();
        _audit.Record("Request.Cancel", nameof(AnalysisRequest), request.Id);
        await _unitOfWork.SaveChanges();
    }

    public async Task CancelRequestedAnalysis(int requestedAnalysisId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var request = await RequireRequestOf(requestedAnalysisId);
        request.CancelItem(requestedAnalysisId);
        _audit.Record("RequestedAnalysis.Cancel", nameof(RequestedAnalysis), requestedAnalysisId, $"Request {request.Id}");
        await _unitOfWork.SaveChanges();
    }

    /// <summary>
    /// Opens a completed analysis again. Allowed for an Administrator, or a LabEmployee with the permission
    /// <see cref="Permissions.CanReopenAnalysis"/>, and only while the request has no issued report.
    /// The reason is kept only in the audit row.
    /// </summary>
    public async Task ReopenRequestedAnalysis(int requestedAnalysisId, string reason)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);
        if (_currentUser.Role != Roles.Administrator && !_currentUser.HasPermission(Permissions.CanReopenAnalysis))
        {
            throw new ForbiddenException(
                $"Reopening an analysis requires the role {Roles.Administrator} or the permission {Permissions.CanReopenAnalysis}.");
        }

        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ValidationException("The reason for reopening is required.");
        }

        if (trimmed.Length > ReopenReasonMaxLength)
        {
            throw new ValidationException($"The reason for reopening must have at most {ReopenReasonMaxLength} characters.");
        }

        var request = await RequireRequestOf(requestedAnalysisId);
        if (await _reports.HasIssuedForRequest(request.Id))
        {
            throw new ConflictException(
                $"Request {request.Id} already has an issued report; revoke it before reopening an analysis.");
        }

        request.Reopen(requestedAnalysisId, _clock.UtcNow);
        _audit.Record("RequestedAnalysis.Reopen", nameof(RequestedAnalysis), requestedAnalysisId, trimmed);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>
    /// Repairs the status of a request from the current processing progress (e.g. after a missed event).
    /// Calling it again without new progress changes nothing. Not audited: it only derives state.
    /// </summary>
    public async Task RecalculateRequestStatus(int requestId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var request = await RequireRequest(requestId);
        await RequestStatusRefresher.Refresh(request, _progress);
        await _unitOfWork.SaveChanges();
    }

    public async Task<RequestDetail> GetRequest(int requestId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var request = await RequireRequest(requestId);
        var types = (await _analysisTypes.GetByIds(request.Items.Select(i => i.AnalysisTypeId).Distinct().ToList()))
            .ToDictionary(t => t.Id);

        var analyses = request.Items
            .Select(i =>
            {
                var type = types[i.AnalysisTypeId];
                return new RequestedAnalysisDetail(
                    i.Id, type.Code, type.Name, type.RequiredSampleType, i.Priority.ToString(), i.Status.ToString());
            })
            .ToList();

        return new RequestDetail(
            request.Id, request.PatientId, request.RequestDate, request.Status.ToString(), request.ClinicalNotes, analyses);
    }

    /// <summary>One page of the patient's requests, newest first; <paramref name="page"/> starts at 1.</summary>
    public async Task<IReadOnlyList<RequestSummary>> ListRequestsByPatient(int patientId, bool onlyOpen, int page, int pageSize)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        if (page < 1)
        {
            throw new ValidationException("The page must be 1 or greater.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            throw new ValidationException($"The page size must be between 1 and {MaxPageSize}.");
        }

        if (await _patients.GetById(patientId) is null)
        {
            throw new NotFoundException($"Patient {patientId} does not exist.");
        }

        var requests = await _requests.ListByPatient(patientId, onlyOpen, page, pageSize);
        return requests.Select(ToSummary).ToList();
    }

    /// <summary>
    /// The logged-in patient's requests, newest first, each with the type and status of its analyses. A read only:
    /// no audit row and no save. The status of an analysis comes from the request itself, not from Lab Processing.
    /// </summary>
    public async Task<IReadOnlyList<PortalRequestSummary>> GetMyRequests()
    {
        var patientId = PatientGuard.Require(_currentUser);

        var requests = (await _requests.ListByPatient(patientId, onlyOpen: false, page: 1, pageSize: MaxPageSize))
            .OrderByDescending(r => r.RequestDate)
            .ThenByDescending(r => r.Id)
            .ToList();
        if (requests.Count == 0)
        {
            return [];
        }

        // One call for the types of all requests (no N+1).
        var typeIds = requests.SelectMany(r => r.Items).Select(i => i.AnalysisTypeId).Distinct().ToList();
        var types = (await _analysisTypes.GetByIds(typeIds)).ToDictionary(t => t.Id);

        return requests
            .Select(r => new PortalRequestSummary(r.Id, r.RequestDate, r.Status.ToString(), r.Items
                .Select(i => types.TryGetValue(i.AnalysisTypeId, out var type)
                    ? new PortalRequestedAnalysis(type.Code, type.Name, i.Status.ToString())
                    : new PortalRequestedAnalysis("?", "?", i.Status.ToString())) // a missing type must not break the page
                .ToList()))
            .ToList();
    }

    private async Task<AnalysisRequest> RequireRequest(int requestId) =>
        await _requests.GetById(requestId) ?? throw new NotFoundException($"Request {requestId} does not exist.");

    private async Task<AnalysisRequest> RequireRequestOf(int requestedAnalysisId) =>
        await _requests.GetByRequestedAnalysisId(requestedAnalysisId)
        ?? throw new NotFoundException($"Requested analysis {requestedAnalysisId} does not exist.");

    private static RequestSummary ToSummary(AnalysisRequest r) =>
        new(r.Id, r.RequestDate, r.Status.ToString(),
            r.Items.Select(i => new RequestedAnalysisSummary(i.Id, i.Status.ToString())).ToList());
}
