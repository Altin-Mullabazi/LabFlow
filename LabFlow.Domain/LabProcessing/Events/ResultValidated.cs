using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Events;

/// <summary>The result of an analysis was validated by an employee other than the one who entered it.</summary>
public sealed record ResultValidated(int ResultId, int ProcessId, int RequestedAnalysisId, DateTime OccurredAt) : IDomainEvent;
