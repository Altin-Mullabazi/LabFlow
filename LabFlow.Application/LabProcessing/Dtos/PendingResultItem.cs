namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>A result waiting for validation, with its values, as listed by <c>ResultService</c>.</summary>
public sealed record PendingResultItem(
    int ResultId,
    int ProcessId,
    int RequestedAnalysisId,
    string Value,
    string? Unit,
    string? NormalRange,
    string? Interpretation);
