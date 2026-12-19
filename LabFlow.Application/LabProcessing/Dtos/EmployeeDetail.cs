namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>
/// An employee with the state of the login account. <see cref="Role"/> is the name of the role; an employee without
/// an account is not active and has no permissions.
/// </summary>
public sealed record EmployeeDetail(
    int EmployeeId,
    string PersonalNumber,
    string FullName,
    string Email,
    string Role,
    string? Specialization,
    bool IsActive,
    bool CanReopenAnalysis);
