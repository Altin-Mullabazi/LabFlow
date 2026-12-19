using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.Shared;

namespace LabFlow.Application.LabProcessing.Services;

/// <summary>
/// Registration, reception, completion and cancellation of samples (DDD 2.4, 2.10, 2.11). Every operation checks the
/// caller's role first. Changes are saved through <see cref="IUnitOfWork"/>; domain events are published only after the
/// change is saved, never inside the transaction. Patients and requested analyses are read only through
/// <see cref="IPatientQuery"/> and <see cref="IRequestedAnalysisQuery"/> (rule M3).
/// </summary>
public sealed class SampleService
{
    private static readonly string[] RegisterRoles = [Roles.LabEmployee, Roles.Technician];
    private static readonly string[] ReadRoles = [Roles.LabEmployee, Roles.Technician, Roles.Administrator];
    private static readonly string[] CloseRoles = [Roles.LabEmployee];

    private readonly ISampleRepository _samples;
    private readonly IAnalysisProcessRepository _processes;
    private readonly IBarcodeGenerator _barcodes;
    private readonly IPatientQuery _patients;
    private readonly IRequestedAnalysisQuery _requestedAnalyses;
    private readonly IEventPublisher _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public SampleService(
        ISampleRepository samples,
        IAnalysisProcessRepository processes,
        IBarcodeGenerator barcodes,
        IPatientQuery patients,
        IRequestedAnalysisQuery requestedAnalyses,
        IEventPublisher events,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _samples = samples;
        _processes = processes;
        _barcodes = barcodes;
        _patients = patients;
        _requestedAnalyses = requestedAnalyses;
        _events = events;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>
    /// Registers a collected sample for an existing patient. The collector is the calling employee and the barcode
    /// comes from <see cref="IBarcodeGenerator"/>. A collection date without a time zone is taken as UTC.
    /// </summary>
    /// <returns>The id of the new sample.</returns>
    public async Task<int> RegisterSample(int patientId, string sampleType, DateTime collectionDate)
    {
        var employeeId = StaffRoleGuard.Require(_currentUser, RegisterRoles);

        if (await _patients.GetPatient(patientId) is null)
        {
            throw new NotFoundException($"Patient {patientId} does not exist.");
        }

        var barcode = await _barcodes.Next();
        var sample = Sample.Collect(patientId, sampleType, AsUtc(collectionDate), employeeId, barcode, _clock.UtcNow);

        await _unitOfWork.InTransaction(async () =>
        {
            await _samples.Add(sample);
            await _unitOfWork.SaveChanges(); // assigns the id used by the audit row
            _audit.Record("SampleRegistered", nameof(Sample), sample.Id, $"Barcode {sample.Barcode}");
            await _unitOfWork.SaveChanges();
        });

        return sample.Id;
    }

    public async Task ReceiveSample(int sampleId)
    {
        StaffRoleGuard.Require(_currentUser, RegisterRoles);

        var sample = await RequireSample(sampleId);
        sample.Receive(_clock.UtcNow);
        _audit.Record("SampleReceived", nameof(Sample), sample.Id);
        await _unitOfWork.SaveChanges();

        // Saved: now the events can be published (never inside the transaction).
        var events = sample.DomainEvents.ToList();
        sample.ClearEvents();
        foreach (var e in events)
        {
            await _events.Publish(e);
        }
    }

    /// <summary>
    /// Completes a sample whose open processes are all done (DDD 2.10). Open processes of analyses cancelled in the
    /// Patient Portal do not block: those still Assigned or Processing are cancelled in the same save, one with an
    /// entered result stays as it is. Every other open process blocks, including a result waiting for validation and
    /// an analysis the Patient Portal does not know. When blocked nothing is saved. Assigning an analysis at the same
    /// time touches the sample, so one of the two saves fails with a <see cref="ConcurrencyException"/>.
    /// </summary>
    public async Task CompleteSample(int sampleId)
    {
        StaffRoleGuard.Require(_currentUser, CloseRoles);

        var sample = await RequireSample(sampleId);
        var open = await _processes.ListOpenBySample(sampleId);
        var cancelledAnalyses = await CancelledAnalyses(open);

        var ofCancelledAnalyses = open.Where(p => cancelledAnalyses.Contains(p.RequestedAnalysisId)).ToList();
        foreach (var process in ofCancelledAnalyses.Where(p => p.IsRunning))
        {
            process.Cancel(); // clean-up, saved together with the sample
        }

        var blockers = open.Except(ofCancelledAnalyses).Select(p => p.Id).ToList();
        if (blockers.Count > 0)
        {
            throw new DomainException(
                $"Sample {sampleId} cannot be completed while it has open analysis processes: {string.Join(", ", blockers)}.");
        }

        sample.Complete(hasOpenProcesses: false);
        _audit.Record("SampleCompleted", nameof(Sample), sample.Id);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>
    /// Cancels a sample and, in the same save, its open processes that are Assigned or Processing.
    /// Processes with an entered result stay as they are.
    /// </summary>
    public async Task CancelSample(int sampleId)
    {
        StaffRoleGuard.Require(_currentUser, CloseRoles);

        var sample = await RequireSample(sampleId);
        var open = await _processes.ListOpenBySample(sampleId);
        foreach (var process in open.Where(p => p.IsRunning))
        {
            process.Cancel();
        }

        sample.Cancel();
        _audit.Record("SampleCancelled", nameof(Sample), sample.Id);
        await _unitOfWork.SaveChanges();
    }

    public async Task<SampleDetail> GetSample(int sampleId)
    {
        StaffRoleGuard.Require(_currentUser, ReadRoles);

        return ToDetail(await RequireSample(sampleId));
    }

    public async Task<SampleDetail> FindByBarcode(string barcode)
    {
        StaffRoleGuard.Require(_currentUser, ReadRoles);

        if (string.IsNullOrWhiteSpace(barcode))
        {
            throw new ValidationException("The barcode is required.");
        }

        var sample = await _samples.FindByBarcode(barcode)
            ?? throw new NotFoundException($"No sample has the barcode '{barcode.Trim()}'.");
        return ToDetail(sample);
    }

    /// <summary>The requested analyses of these processes that are cancelled in the Patient Portal (one call).</summary>
    private async Task<HashSet<int>> CancelledAnalyses(IReadOnlyList<AnalysisProcess> processes)
    {
        if (processes.Count == 0)
        {
            return [];
        }

        var infos = await _requestedAnalyses.GetRequestedAnalyses(
            processes.Select(p => p.RequestedAnalysisId).Distinct().ToList());
        return infos
            .Where(i => i.Status == RequestedAnalysisStatusInfo.Cancelled)
            .Select(i => i.RequestedAnalysisId)
            .ToHashSet();
    }

    private async Task<Sample> RequireSample(int sampleId) =>
        await _samples.GetById(sampleId) ?? throw new NotFoundException($"Sample {sampleId} does not exist.");

    private static SampleDetail ToDetail(Sample s) =>
        new(s.Id, s.PatientId, s.SampleType, s.CollectionDate, s.Status.ToString(), s.Barcode);

    /// <summary>PostgreSQL stores UTC; a value without a time zone is taken as UTC, a local one is converted.</summary>
    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
