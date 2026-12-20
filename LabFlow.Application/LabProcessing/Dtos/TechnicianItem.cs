namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>An active technician to assign analyses to; no email and no personal number.</summary>
public sealed record TechnicianItem(int EmployeeId, string FullName, string? Specialization);
