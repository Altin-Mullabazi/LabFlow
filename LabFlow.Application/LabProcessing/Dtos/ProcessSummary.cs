namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>
/// An analysis process as listed by <c>AnalysisProcessService</c>, without the values of its result.
/// <see cref="Status"/> and <see cref="ResultStatus"/> are the names of the statuses; the result fields are null
/// while there is no result.
/// </summary>
public sealed record ProcessSummary(
    int ProcessId,
    int RequestedAnalysisId,
    int EmployeeId,
    string Status,
    bool IsOpen,
    int? ResultId,
    string? ResultStatus);
