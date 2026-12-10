using System.Security.Claims;
using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace LabFlow.Api.Security;

/// <summary>
/// Runs after the token signature and lifetime are valid, on every staff request (DDD 0.7). Loads the account
/// through <see cref="IStaffAccountGateway"/>: a missing or deactivated account fails authentication (401);
/// otherwise the principal is rebuilt from the token's employee id plus the current role and permissions,
/// so a change of role or permission takes effect on the next request.
/// </summary>
public static class StaffAccountLoader
{
    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        var subject = context.Principal?.FindFirst(StaffClaims.Subject)?.Value;
        if (!int.TryParse(subject, out var employeeId))
        {
            context.Fail("The token has no valid employee id.");
            return;
        }

        var gateway = context.HttpContext.RequestServices.GetRequiredService<IStaffAccountGateway>();
        var state = await gateway.GetAccountState(employeeId);
        if (state is null || !state.IsActive)
        {
            context.Fail("The staff account does not exist or is deactivated.");
            return;
        }

        context.Principal = CreatePrincipal(state, context.Scheme.Name);
    }

    public static ClaimsPrincipal CreatePrincipal(StaffAccountState state, string authenticationType)
    {
        var identity = new ClaimsIdentity(authenticationType, StaffClaims.Subject, StaffClaims.Role);
        identity.AddClaim(new Claim(StaffClaims.Subject, state.EmployeeId.ToString()));
        identity.AddClaim(new Claim(StaffClaims.Kind, StaffClaims.StaffKind));
        if (!string.IsNullOrEmpty(state.Role))
        {
            identity.AddClaim(new Claim(StaffClaims.Role, state.Role));
        }

        foreach (var permission in state.Permissions)
        {
            identity.AddClaim(new Claim(StaffClaims.Permission, permission));
        }

        return new ClaimsPrincipal(identity);
    }
}
