using LabFlow.Application.Shared.Auth;

namespace LabFlow.Infrastructure.Shared.Identity;

/// <summary>
/// Placeholder until the Employee entity exists: no role is known, so role policies deny access.
/// TODO (M2): replace with a reader of Employee.Role in Infrastructure.LabProcessing and register it in the composition root.
/// </summary>
public sealed class UnknownEmployeeRoleReader : IEmployeeRoleReader
{
    public Task<string?> GetRole(int employeeId) => Task.FromResult<string?>(null);
}
