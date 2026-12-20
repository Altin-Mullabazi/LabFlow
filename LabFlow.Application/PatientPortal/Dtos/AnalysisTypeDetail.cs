namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>An analysis type of the catalog; <see cref="PlannedDuration"/> is in minutes.</summary>
public sealed record AnalysisTypeDetail(
    int AnalysisTypeId,
    string Code,
    string Name,
    string Description,
    string RequiredSampleType,
    int PlannedDuration);
