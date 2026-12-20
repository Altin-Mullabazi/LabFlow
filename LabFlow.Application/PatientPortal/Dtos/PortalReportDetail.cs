namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>An issued report as the patient sees it: the report and its validated results, without Lab Processing ids.</summary>
public sealed record PortalReportDetail(
    int ReportId,
    string ReportNumber,
    DateTime IssuedAt,
    IReadOnlyList<PortalReportResult> Results);

public sealed record PortalReportResult(
    string AnalysisTypeCode,
    string AnalysisTypeName,
    string Value,
    string? Unit,
    string? NormalRange,
    string? Interpretation);
