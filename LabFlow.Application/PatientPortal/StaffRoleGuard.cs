using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;

namespace LabFlow.Application.PatientPortal;

/// <summary>
/// Role check for Patient Portal staff operations: the caller must be a staff member with one of the allowed roles.
/// It is the first check of every operation, so a caller without the role learns nothing else. Same behavior as the
/// Lab Processing guard, kept separate because the modules do not reference each other's internals.
/// </summary>
internal static class StaffRoleGuard
{
    /// <returns>The caller's employee id.</returns>
    public static int Require(ICurrentUser user, params string[] allowedRoles)
    {
        UserKind kind;
        try
        {
            kind = user.Kind;
        }
        catch (InvalidOperationException)
        {
            // No authenticated user in this request.
            throw Forbidden(allowedRoles);
        }

        if (kind != UserKind.Staff
            || user.EmployeeId is not int employeeId
            || user.Role is not { } role
            || !allowedRoles.Contains(role, StringComparer.Ordinal))
        {
            throw Forbidden(allowedRoles);
        }

        return employeeId;
    }

    private static ForbiddenException Forbidden(string[] allowedRoles) =>
        new($"This operation requires a staff member with the role {string.Join(" or ", allowedRoles)}.");
}
