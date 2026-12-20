using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Entities;

/// <summary>
/// A sample taken from a patient (DDD 2.3, 2.11). Lifecycle: Collected → Received → Processing → Completed;
/// it can be Cancelled from any state before Completed. <see cref="PatientId"/> is a plain domain reference to
/// the Patient Portal module (only an int id); the database foreign key is declared in
/// Infrastructure.Shared.CrossModuleForeignKeys.
/// </summary>
public class Sample : AggregateRoot
{
    public const int SampleTypeMaxLength = 100;
    public const int BarcodeMaxLength = 50;

    private Sample() { }

    private Sample(int patientId, string sampleType, DateTime collectionDate, int collectedByEmployeeId, string barcode)
    {
        PatientId = patientId;
        SampleType = sampleType;
        CollectionDate = collectionDate;
        CollectedByEmployeeId = collectedByEmployeeId;
        Barcode = barcode;
        Status = SampleStatus.Collected;
    }

    public int PatientId { get; private set; }

    /// <summary>Stored trimmed, with the letter case given; compare with <see cref="IsOfType"/>.</summary>
    public string SampleType { get; private set; } = null!;

    public DateTime CollectionDate { get; private set; }

    public SampleStatus Status { get; private set; }

    public string Barcode { get; private set; } = null!;

    public int CollectedByEmployeeId { get; private set; }

    public static Sample Collect(
        int patientId, string sampleType, DateTime collectionDate, int collectedByEmployeeId, string barcode, DateTime now)
    {
        if (patientId <= 0)
        {
            throw new DomainException("The patient id must be positive.");
        }

        if (collectedByEmployeeId <= 0)
        {
            throw new DomainException("The id of the employee who collected the sample must be positive.");
        }

        if (collectionDate > now)
        {
            throw new DomainException("The collection date cannot be in the future.");
        }

        return new Sample(
            patientId,
            Required(sampleType, "sample type", SampleTypeMaxLength),
            collectionDate,
            collectedByEmployeeId,
            Required(barcode, "barcode", BarcodeMaxLength));
    }

    /// <summary>True if this sample is of the given type, ignoring letter case and surrounding spaces.</summary>
    public bool IsOfType(string sampleType) =>
        string.Equals(SampleType, sampleType?.Trim(), StringComparison.OrdinalIgnoreCase);

    public void Receive(DateTime now)
    {
        EnsureStatus("received", SampleStatus.Collected);

        Status = SampleStatus.Received;
        AddEvent(new SampleReceived(Id, PatientId, SampleType, CollectionDate, now));
    }

    /// <summary>Starts processing. Calling it again while processing has no effect.</summary>
    public void MarkProcessing()
    {
        if (Status == SampleStatus.Processing)
        {
            return;
        }

        EnsureStatus("marked as processing", SampleStatus.Received);
        Status = SampleStatus.Processing;
    }

    /// <param name="hasOpenProcesses">True while any analysis of this sample is still open.</param>
    public void Complete(bool hasOpenProcesses)
    {
        EnsureStatus("completed", SampleStatus.Processing);

        if (hasOpenProcesses)
        {
            throw new DomainException("The sample cannot be completed while it still has open processes.");
        }

        Status = SampleStatus.Completed;
    }

    public void Cancel()
    {
        EnsureStatus("cancelled", SampleStatus.Collected, SampleStatus.Received, SampleStatus.Processing);
        Status = SampleStatus.Cancelled;
    }

    private void EnsureStatus(string action, params SampleStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new DomainException(
                $"A sample can be {action} only when it is {string.Join(" or ", allowed)}; this sample is {Status}.");
        }
    }

    private static string Required(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"The {name} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException($"The {name} must have at most {maxLength} characters.");
        }

        return trimmed;
    }
}
