namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>
/// A result waiting for validation, with its values, as listed by <c>ResultService</c>.
/// <see cref="AnalysisTypeCode"/> and <see cref="AnalysisTypeName"/> come from the Patient Portal; "?" when it does
/// not know the requested analysis.
/// </summary>
public sealed record PendingResultItem(
    int ResultId,
    int ProcessId,
    int RequestedAnalysisId,
    string Value,
    string? Unit,
    string? NormalRange,
    string? Interpretation,
    string AnalysisTypeCode,
    string AnalysisTypeName);
