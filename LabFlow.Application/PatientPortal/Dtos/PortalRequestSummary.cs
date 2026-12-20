namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>
/// One request of the logged-in patient, as the portal shows it. <see cref="Status"/> is the name of the request
/// status. Clinical notes, priorities and internal analysis ids are deliberately left out.
/// </summary>
public sealed record PortalRequestSummary(
    int RequestId,
    DateTime RequestDate,
    string Status,
    IReadOnlyList<PortalRequestedAnalysis> Analyses);
