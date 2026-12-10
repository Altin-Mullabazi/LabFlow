using Microsoft.AspNetCore.Identity;

namespace LabFlow.Infrastructure.Shared.Identity;

/// <summary>
/// Login account of a staff member (DDD 0.7). Holds credentials, the active flag, lockout state and, as user claims,
/// the permissions. It stores no role: the only source of the role is <c>Employee.Role</c>.
/// Lives in Infrastructure; the domain does not know it.
/// </summary>
public class StaffUser : IdentityUser<int>
{
    /// <summary>The employee this account belongs to (unique). FK to the employee table is added with the Employee entity.</summary>
    public int EmployeeId { get; set; }

    public bool IsActive { get; set; } = true;
}
