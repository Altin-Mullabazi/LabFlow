using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Events;

/// <summary>A collected sample was received in the laboratory.</summary>
public sealed record SampleReceived(
    int SampleId,
    int PatientId,
    string SampleType,
    DateTime CollectionDate,
    DateTime OccurredAt) : IDomainEvent;
