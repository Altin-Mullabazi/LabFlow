using LabFlow.Domain.PatientPortal.Enums;

namespace LabFlow.Domain.PatientPortal.ValueObjects;

/// <summary>
/// The progress of one requested analysis in Lab Processing and when it last changed
/// (empty when nothing has happened yet). Two values are equal when both fields are equal.
/// </summary>
public sealed record ProgressInfo(AnalysisProgress Progress, DateTime? ChangedAt);
