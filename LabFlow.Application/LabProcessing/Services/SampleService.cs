using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;

namespace LabFlow.Application.LabProcessing.Services;

/// <summary>
/// Registration and reception of samples (DDD 2.4, 2.11). Every operation checks the caller's role first.
/// Changes are saved through <see cref="IUnitOfWork"/>; domain events are published only after the change is saved,
/// never inside the transaction. Patients are read only through <see cref="IPatientQuery"/> (rule M3).
/// </summary>
public sealed class SampleService
{
    private static readonly string[] RegisterRoles = [Roles.LabEmployee, Roles.Technician];
    private static readonly string[] ReadRoles = [Roles.LabEmployee, Roles.Technician, Roles.Administrator];

    private readonly ISampleRepository _samples;
    private readonly IBarcodeGenerator _barcodes;
    private readonly IPatientQuery _patients;
    private readonly IEventPublisher _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public SampleService(
        ISampleRepository samples,
        IBarcodeGenerator barcodes,
        IPatientQuery patients,
        IEventPublisher events,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _samples = samples;
        _barcodes = barcodes;
        _patients = patients;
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
