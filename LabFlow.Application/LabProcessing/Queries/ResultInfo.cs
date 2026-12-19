namespace LabFlow.Application.LabProcessing.Queries;

/// <summary>What other modules (Patient Portal reports) may know about a validated result.</summary>
public sealed record ResultInfo(
    int ResultId,
    int RequestedAnalysisId,
    int ProcessId,
    string Value,
    string? Unit,
    string? NormalRange,
    string? Interpretation,
    DateTime ValidatedAt);
