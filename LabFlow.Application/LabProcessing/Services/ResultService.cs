using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;

namespace LabFlow.Application.LabProcessing.Services;

/// <summary>
/// Recording, validation and rejection of analysis results (DDD 2.4, 2.10, 2.11). Every operation checks the
/// caller's role first. Changes are saved through <see cref="IUnitOfWork"/>; domain events are published only after
/// the change is saved, never inside the transaction. Requested analyses are read only through
/// <see cref="IRequestedAnalysisQuery"/> (rule M3).
/// </summary>
public sealed class ResultService
{
    public const int MaxPageSize = 100;

    /// <summary>The analysis type code and name shown when the Patient Portal does not know the requested analysis.</summary>
    private const string UnknownAnalysisType = "?";

    private static readonly string[] TechnicianRole = [Roles.Technician];

    private readonly IAnalysisProcessRepository _processes;
    private readonly IStaffAccountGateway _accounts;
    private readonly IRequestedAnalysisQuery _requestedAnalyses;
    private readonly IEventPublisher _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public ResultService(
        IAnalysisProcessRepository processes,
        IStaffAccountGateway accounts,
        IRequestedAnalysisQuery requestedAnalyses,
        IEventPublisher events,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _processes = processes;
        _accounts = accounts;
        _requestedAnalyses = requestedAnalyses;
        _events = events;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>The assigned technician records the result of a process that is being processed.</summary>
    /// <returns>The id of the new result.</returns>
    public async Task<int> RecordResult(int processId, string value, string? unit, string? normalRange, string? interpretation)
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, TechnicianRole);

        var process = await _processes.GetById(processId)
            ?? throw new NotFoundException($"Analysis process {processId} does not exist.");

        var info = await _requestedAnalyses.GetRequestedAnalysis(process.RequestedAnalysisId)
            ?? throw new NotFoundException($"Requested analysis {process.RequestedAnalysisId} does not exist.");
        if (info.Status == RequestedAnalysisStatusInfo.Cancelled)
        {
            throw new ConflictException($"Requested analysis {process.RequestedAnalysisId} has been cancelled.");
        }

        process.RecordResult(callerEmployeeId, value, unit, normalRange, interpretation, _clock.UtcNow);
        var result = process.Result!;

        await _unitOfWork.InTransaction(async () =>
        {
            await _unitOfWork.SaveChanges(); // assigns the result id used by the audit row
            _audit.Record("ResultRecorded", nameof(Result), result.Id, $"Process {process.Id}");
            await _unitOfWork.SaveChanges();
        });

        return result.Id;
    }

    /// <summary>
    /// Another active technician validates an entered result. If two validators act at the same time, the second
    /// gets a <see cref="ConcurrencyException"/> from the unit of work.
    /// </summary>
    public Task ValidateResult(int resultId) =>
        Review(resultId, "ResultValidated", (process, caller, now) => process.ValidateResult(caller, now));

    /// <summary>Another active technician rejects an entered result; same rules as <see cref="ValidateResult"/>.</summary>
    public Task RejectResult(int resultId) =>
        Review(resultId, "ResultRejected", (process, caller, now) => process.RejectResult(caller, now));

    /// <summary>
    /// Entered results that the caller may validate (not the caller's own), ordered by process id; page starts at 1.
    /// Results whose requested analysis was cancelled in the Patient Portal are left out after paging, so a page
    /// can be shorter than <paramref name="pageSize"/> even when more pages follow.
    /// </summary>
    public async Task<IReadOnlyList<PendingResultItem>> GetPendingValidation(int page, int pageSize)
    {
        var callerEmployeeId = await RequireActiveTechnician();

        if (page <= 0)
        {
            throw new ValidationException("The page must be positive.");
        }

        if (pageSize <= 0 || pageSize > MaxPageSize)
        {
            throw new ValidationException($"The page size must be between 1 and {MaxPageSize}.");
        }

        var processes = await _processes.ListPendingValidation(callerEmployeeId, page, pageSize);
        if (processes.Count == 0)
        {
            return [];
        }

        // One call for the whole page (no N+1).
        var infos = (await _requestedAnalyses.GetRequestedAnalyses(
                processes.Select(p => p.RequestedAnalysisId).Distinct().ToList()))
            .ToDictionary(i => i.RequestedAnalysisId);

        return processes
            .Select(p => (Process: p, Info: infos.GetValueOrDefault(p.RequestedAnalysisId)))
            .Where(x => x.Info?.Status != RequestedAnalysisStatusInfo.Cancelled)
            .Select(x => new PendingResultItem(
                x.Process.Result!.Id, x.Process.Id, x.Process.RequestedAnalysisId, x.Process.Result.Value,
                x.Process.Result.Unit, x.Process.Result.NormalRange, x.Process.Result.Interpretation,
                x.Info?.AnalysisTypeCode ?? UnknownAnalysisType, x.Info?.AnalysisTypeName ?? UnknownAnalysisType))
            .ToList();
    }

    private async Task Review(int resultId, string auditAction, Action<AnalysisProcess, int, DateTime> review)
    {
        var callerEmployeeId = await RequireActiveTechnician();

        var process = await _processes.GetByResultId(resultId)
            ?? throw new NotFoundException($"Result {resultId} does not exist.");

        if (process.EmployeeId == callerEmployeeId)
        {
            throw new ForbiddenException("The employee who entered the result cannot validate or reject it.");
        }

        review(process, callerEmployeeId, _clock.UtcNow);
        _audit.Record(auditAction, nameof(Result), resultId, $"Process {process.Id}");
        await _unitOfWork.SaveChanges();

        // Saved: now the events can be published (never inside the transaction).
        var events = process.DomainEvents.ToList();
        process.ClearEvents();
        foreach (var e in events)
        {
            await _events.Publish(e);
        }
    }

    /// <returns>The caller's employee id.</returns>
    private async Task<int> RequireActiveTechnician()
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, TechnicianRole);

        var account = await _accounts.GetAccountState(callerEmployeeId);
        if (account is not { IsActive: true })
        {
            throw new ForbiddenException("This operation requires an active staff account.");
        }

        return callerEmployeeId;
    }
}
