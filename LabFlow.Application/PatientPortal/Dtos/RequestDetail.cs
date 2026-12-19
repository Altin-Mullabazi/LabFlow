namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>
/// An analysis request as returned by <c>AnalysisRequestService</c>, with every analysis it contains.
/// <see cref="Status"/> is the name of the request status.
/// </summary>
public sealed record RequestDetail(
    int RequestId,
    int PatientId,
    DateTime RequestDate,
    string Status,
    string ClinicalNotes,
    IReadOnlyList<RequestedAnalysisDetail> Analyses);

/// <summary>
/// One analysis of a <see cref="RequestDetail"/>, with its analysis type. <see cref="Priority"/> and
/// <see cref="Status"/> are the names of the values.
/// </summary>
public sealed record RequestedAnalysisDetail(
    int RequestedAnalysisId,
    string Code,
    string Name,
    string RequiredSampleType,
    string Priority,
    string Status);
