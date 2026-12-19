namespace LabFlow.Application.LabProcessing.Queries;

/// <summary>
/// The progress of one requested analysis. <see cref="ChangedAt"/> is the validation time when
/// <see cref="Progress"/> is <see cref="ProcessingProgress.ResultValidated"/>, otherwise null.
/// </summary>
public sealed record ProgressItem(int RequestedAnalysisId, ProcessingProgress Progress, DateTime? ChangedAt);
