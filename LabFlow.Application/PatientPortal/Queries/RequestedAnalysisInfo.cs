namespace LabFlow.Application.PatientPortal.Queries;

/// <summary>
/// What other modules may know about one requested analysis: the request and patient it belongs to,
/// the analysis type (id, code and name) and the sample type it needs, its priority and its status.
/// </summary>
public sealed record RequestedAnalysisInfo(
    int RequestedAnalysisId,
    int RequestId,
    int PatientId,
    int AnalysisTypeId,
    string RequiredSampleType,
    AnalysisPriorityInfo Priority,
    RequestedAnalysisStatusInfo Status,
    string AnalysisTypeCode,
    string AnalysisTypeName);
