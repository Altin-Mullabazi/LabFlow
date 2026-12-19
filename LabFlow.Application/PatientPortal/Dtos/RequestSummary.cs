namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>
/// An analysis request as listed by <c>AnalysisRequestService</c>, with the status of each analysis.
/// <see cref="Status"/> is the name of the request status.
/// </summary>
public sealed record RequestSummary(
    int RequestId,
    DateTime RequestDate,
    string Status,
    IReadOnlyList<RequestedAnalysisSummary> Analyses);

/// <summary>One analysis of a <see cref="RequestSummary"/>. <see cref="Status"/> is the name of its status.</summary>
public sealed record RequestedAnalysisSummary(int RequestedAnalysisId, string Status);
