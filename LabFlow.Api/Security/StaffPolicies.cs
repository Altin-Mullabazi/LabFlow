using System.Reflection;
using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Authorization;

namespace LabFlow.Api.Security;

/// <summary>
/// Authorization policies. <see cref="Staff"/> = any active staff member; one policy per role, named as the role
/// in <see cref="Roles"/>; one policy per permission, named as the permission in <see cref="Permissions"/>.
/// Usage: <c>[Authorize(Policy = Roles.Administrator)]</c>, <c>[Authorize(Policy = Permissions.CanReopenAnalysis)]</c>.
/// </summary>
public static class StaffPolicies
{
    public const string Staff = "Staff";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(Staff, p => p.RequireAuthenticatedUser().RequireClaim(StaffClaims.Kind, StaffClaims.StaffKind));

        foreach (var role in ConstantsOf(typeof(Roles)))
        {
            options.AddPolicy(role, p => p.RequireAuthenticatedUser().RequireClaim(StaffClaims.Role, role));
        }

        foreach (var permission in ConstantsOf(typeof(Permissions)))
        {
            options.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireClaim(StaffClaims.Permission, permission));
        }
    }

    /// <summary>The string constants of a class such as <see cref="Roles"/> or <see cref="Permissions"/>.</summary>
    public static IEnumerable<string> ConstantsOf(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);
}
