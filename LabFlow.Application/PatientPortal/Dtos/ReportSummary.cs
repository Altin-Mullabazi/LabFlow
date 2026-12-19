namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>
/// A report as listed by <c>ReportService</c>. <see cref="Status"/> is the name of the report status;
/// <see cref="IssuedAt"/> and <see cref="DocumentLocation"/> are null for a draft; <see cref="ResultIds"/> ascending.
/// </summary>
public sealed record ReportSummary(
    int ReportId,
    string ReportNumber,
    int RequestId,
    string Status,
    DateTime? IssuedAt,
    string? DocumentLocation,
    IReadOnlyList<int> ResultIds);
