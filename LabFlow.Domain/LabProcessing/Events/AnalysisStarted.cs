using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Events;

/// <summary>The assigned employee started processing an analysis.</summary>
public sealed record AnalysisStarted(int ProcessId, int RequestedAnalysisId, DateTime OccurredAt) : IDomainEvent;
