namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>
/// The profile of the calling staff member. <see cref="EmployeeId"/>, <see cref="Role"/> and
/// <see cref="Permissions"/> are the current state of the account, read on this request (not taken from the token);
/// the other fields come from the employee.
/// </summary>
public sealed record MyProfile(
    int EmployeeId,
    string FullName,
    string Email,
    string Role,
    string? Specialization,
    IReadOnlyList<string> Permissions);
