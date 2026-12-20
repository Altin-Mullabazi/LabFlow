namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>
/// One running analysis process of a worklist. <see cref="Status"/> is the process status name (Assigned or
/// Processing); <see cref="Priority"/> is the priority of the requested analysis, "Routine" or "Urgent".
/// <see cref="AnalysisTypeCode"/> and <see cref="AnalysisTypeName"/> come from the Patient Portal.
/// </summary>
public sealed record WorklistItem(
    int ProcessId, int SampleId, int RequestedAnalysisId, string Status, string Priority,
    string AnalysisTypeCode, string AnalysisTypeName);
