using LabFlow.Application.PatientPortal.Auth;
using Microsoft.AspNetCore.Authorization;

namespace LabFlow.Api.Security;

/// <summary>
/// The patient policy. Patient endpoints name both the scheme and the policy:
/// <c>[Authorize(AuthenticationSchemes = PatientSecurity.Scheme, Policy = PatientPolicies.Patient)]</c>.
/// </summary>
public static class PatientPolicies
{
    public const string Patient = "Patient";

    public static void Configure(AuthorizationOptions options) =>
        options.AddPolicy(Patient, p => p
            .AddAuthenticationSchemes(PatientSecurity.Scheme)
            .RequireAuthenticatedUser()
            .RequireClaim(PatientTokenDefaults.KindClaim, PatientTokenDefaults.Kind));
}
