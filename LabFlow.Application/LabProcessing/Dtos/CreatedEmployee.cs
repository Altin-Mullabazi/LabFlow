namespace LabFlow.Application.LabProcessing.Dtos;

/// <summary>
/// The new employee and the temporary password of the account. The password is returned only here, once, for the
/// administrator to hand over; it is not stored in clear, audited or logged.
/// </summary>
public sealed record CreatedEmployee(int EmployeeId, string TemporaryPassword);
