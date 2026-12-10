namespace LabFlow.Application.Shared.Auth;

/// <summary>
/// Reads the role of an employee from <c>Employee.Role</c>, the only source of the role (Identity stores none).
/// Implemented by the Lab Processing module (M2) once the Employee entity exists.
/// </summary>
public interface IEmployeeRoleReader
{
    Task<string?> GetRole(int employeeId);
}
