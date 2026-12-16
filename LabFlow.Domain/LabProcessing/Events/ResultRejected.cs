using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Events;

/// <summary>The result of an analysis was rejected by an employee other than the one who entered it.</summary>
public sealed record ResultRejected(int ResultId, int ProcessId, int RequestedAnalysisId, DateTime OccurredAt) : IDomainEvent;
