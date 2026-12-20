using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;

namespace LabFlow.Application.LabProcessing.Services;

/// <summary>
/// Assignment, start, cancellation and worklists of analysis processes (DDD 2.4, 2.10, 2.11). Every operation checks the
/// caller's role first. Changes are saved through <see cref="IUnitOfWork"/>; domain events are published only after
/// the change is saved, never inside the transaction. Requested analyses are read only through
/// <see cref="IRequestedAnalysisQuery"/> (rule M3).
/// </summary>
public sealed class AnalysisProcessService
{
    private static readonly string[] ManageRoles = [Roles.LabEmployee, Roles.Administrator];
    private static readonly string[] StartRoles = [Roles.Technician];
    /// <summary>The analysis type code and name shown when the Patient Portal does not know the requested analysis.</summary>
    private const string UnknownAnalysisType = "?";

    private static readonly string[] ReadRoles = [Roles.LabEmployee, Roles.Technician, Roles.Administrator];

    public const int MaxPageSize = 100;

    private readonly IAnalysisProcessRepository _processes;
    private readonly ISampleRepository _samples;
    private readonly IEmployeeRepository _employees;
    private readonly IStaffAccountGateway _accounts;
    private readonly IRequestedAnalysisQuery _requestedAnalyses;
    private readonly IEventPublisher _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public AnalysisProcessService(
        IAnalysisProcessRepository processes,
        ISampleRepository samples,
        IEmployeeRepository employees,
        IStaffAccountGateway accounts,
        IRequestedAnalysisQuery requestedAnalyses,
        IEventPublisher events,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _processes = processes;
        _samples = samples;
        _employees = employees;
        _accounts = accounts;
        _requestedAnalyses = requestedAnalyses;
        _events = events;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>
    /// Assigns a requested analysis on a received sample to an active technician. The checks run in a fixed order
    /// and the first one that fails decides the error. The sample is touched, so that completing it at the same time
    /// fails with a concurrency conflict; the unique index on open processes is the last guarantee.
    /// </summary>
    /// <returns>The id of the new process.</returns>
    public async Task<int> AssignAnalysis(int sampleId, int requestedAnalysisId, int employeeId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var sample = await RequireSample(sampleId);
        if (sample.Status is not (SampleStatus.Received or SampleStatus.Processing))
        {
            throw new DomainException(
                $"An analysis can be assigned only on a sample that is Received or Processing; this sample is {sample.Status}.");
        }

        var info = await RequireRequestedAnalysis(requestedAnalysisId);
        if (info.Status is RequestedAnalysisStatusInfo.Completed or RequestedAnalysisStatusInfo.Cancelled)
        {
            throw new ConflictException($"Requested analysis {requestedAnalysisId} is already {info.Status}.");
        }

        if (!sample.IsOfType(info.RequiredSampleType))
        {
            throw new DomainException(
                $"The analysis needs a {info.RequiredSampleType} sample; this sample is {sample.SampleType}.");
        }

        if (sample.PatientId != info.PatientId)
        {
            throw new DomainException("The sample and the requested analysis belong to different patients.");
        }

        await EnsureActiveTechnician(employeeId);

        if (await _processes.HasOpenForRequestedAnalysis(requestedAnalysisId))
        {
            throw new ConflictException($"Requested analysis {requestedAnalysisId} already has an open process.");
        }

        sample.Touch();
        var process = AnalysisProcess.Assign(sampleId, requestedAnalysisId, employeeId);

        await _unitOfWork.InTransaction(async () =>
        {
            await _processes.Add(process);
            await _unitOfWork.SaveChanges(); // assigns the id used by the audit row
            _audit.Record("AnalysisAssigned", nameof(AnalysisProcess), process.Id,
                $"Sample {sampleId}, requested analysis {requestedAnalysisId}, employee {employeeId}");
            await _unitOfWork.SaveChanges();
        });

        return process.Id;
    }

    /// <summary>
    /// The assigned technician starts the process; the sample moves to Processing if this is its first process.
    /// </summary>
    public async Task StartProcess(int processId)
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, StartRoles);

        var process = await RequireProcess(processId);
        var info = await RequireRequestedAnalysis(process.RequestedAnalysisId);
        if (info.Status == RequestedAnalysisStatusInfo.Cancelled)
        {
            throw new ConflictException($"Requested analysis {process.RequestedAnalysisId} has been cancelled.");
        }

        var sample = await RequireSample(process.SampleId);
        process.Start(callerEmployeeId, _clock.UtcNow);
        sample.MarkProcessing();
        _audit.Record("AnalysisStarted", nameof(AnalysisProcess), process.Id);
        await _unitOfWork.SaveChanges();

        // Saved: now the events can be published (never inside the transaction).
        var events = process.DomainEvents.ToList();
        process.ClearEvents();
        foreach (var e in events)
        {
            await _events.Publish(e);
        }
    }

    public async Task CancelProcess(int processId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var process = await RequireProcess(processId);
        process.Cancel();
        _audit.Record("ProcessCancelled", nameof(AnalysisProcess), process.Id);
        await _unitOfWork.SaveChanges();
    }

    public async Task<IReadOnlyList<ProcessSummary>> ListProcessesBySample(int sampleId)
    {
        StaffRoleGuard.Require(_currentUser, ReadRoles);

        await RequireSample(sampleId);
        var processes = await _processes.ListBySample(sampleId);
        if (processes.Count == 0)
        {
            return [];
        }

        // One call for the whole list (no N+1), for the names of the analysis types.
        var infos = (await _requestedAnalyses.GetRequestedAnalyses(
                processes.Select(p => p.RequestedAnalysisId).Distinct().ToList()))
            .ToDictionary(i => i.RequestedAnalysisId);

        return processes.Select(p => ToSummary(p, infos.GetValueOrDefault(p.RequestedAnalysisId))).ToList();
    }

    /// <summary>
    /// The running work (Assigned or Processing) of an employee: Urgent first, then by process id, paged; page starts
    /// at 1. A technician sees only their own worklist. Processes whose requested analysis is cancelled in the Patient
    /// Portal (D17), or that the Patient Portal does not know, are left out. No side effects.
    /// </summary>
    public async Task<IReadOnlyList<WorklistItem>> GetWorklist(int employeeId, int page, int pageSize)
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, ReadRoles);

        if (_currentUser.Role == Roles.Technician && employeeId != callerEmployeeId)
        {
            throw new ForbiddenException("A technician can see only their own worklist.");
        }

        if (page <= 0)
        {
            throw new ValidationException("The page must be positive.");
        }

        if (pageSize <= 0 || pageSize > MaxPageSize)
        {
            throw new ValidationException($"The page size must be between 1 and {MaxPageSize}.");
        }

        if (await _employees.GetById(employeeId) is null)
        {
            throw new NotFoundException($"Employee {employeeId} does not exist.");
        }

        var running = await _processes.ListRunningByEmployee(employeeId);
        if (running.Count == 0)
        {
            return [];
        }

        // One call for the whole list (no N+1).
        var infos = (await _requestedAnalyses.GetRequestedAnalyses(
                running.Select(p => p.RequestedAnalysisId).Distinct().ToList()))
            .ToDictionary(i => i.RequestedAnalysisId);

        return running
            .Select(p => (Process: p, Info: infos.GetValueOrDefault(p.RequestedAnalysisId)))
            .Where(x => x.Info is not null && x.Info.Status != RequestedAnalysisStatusInfo.Cancelled)
            .OrderBy(x => x.Info!.Priority == AnalysisPriorityInfo.Urgent ? 0 : 1)
            .ThenBy(x => x.Process.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new WorklistItem(
                x.Process.Id, x.Process.SampleId, x.Process.RequestedAnalysisId, x.Process.Status.ToString(),
                x.Info!.Priority.ToString(), x.Info.AnalysisTypeCode, x.Info.AnalysisTypeName))
            .ToList();
    }

    private async Task EnsureActiveTechnician(int employeeId)
    {
        var employee = await _employees.GetById(employeeId)
            ?? throw new NotFoundException($"Employee {employeeId} does not exist.");

        if (employee.Role != EmployeeRole.Technician)
        {
            throw new DomainException($"Analyses are assigned only to technicians; employee {employeeId} is {employee.Role}.");
        }

        var account = await _accounts.GetAccountState(employeeId);
        if (account is not { IsActive: true })
        {
            throw new DomainException($"Employee {employeeId} has no active account.");
        }
    }

    private async Task<Sample> RequireSample(int sampleId) =>
        await _samples.GetById(sampleId) ?? throw new NotFoundException($"Sample {sampleId} does not exist.");

    private async Task<AnalysisProcess> RequireProcess(int processId) =>
        await _processes.GetById(processId)
        ?? throw new NotFoundException($"Analysis process {processId} does not exist.");

    private async Task<RequestedAnalysisInfo> RequireRequestedAnalysis(int requestedAnalysisId) =>
        await _requestedAnalyses.GetRequestedAnalysis(requestedAnalysisId)
        ?? throw new NotFoundException($"Requested analysis {requestedAnalysisId} does not exist.");

    /// <param name="info">The requested analysis as the Patient Portal knows it; null gives "?" for the type names.</param>
    private static ProcessSummary ToSummary(AnalysisProcess p, RequestedAnalysisInfo? info) =>
        new(p.Id, p.RequestedAnalysisId, p.EmployeeId, p.Status.ToString(), p.IsOpen, p.Result?.Id, p.Result?.Status.ToString(),
            info?.AnalysisTypeCode ?? UnknownAnalysisType, info?.AnalysisTypeName ?? UnknownAnalysisType);
}
