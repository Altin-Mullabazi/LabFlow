using System.Text;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LabFlow.Api.Security;

public static class PatientSecurity
{
    public const string Scheme = "PatientBearer";

    /// <summary>
    /// A second JWT bearer scheme for patient tokens (DDD 0.3, 1.7): same key and issuer as the staff scheme, audience
    /// <see cref="PatientTokenDefaults.Audience"/>. There is no account loader: the patient's kind and id come from the
    /// token itself. The staff scheme stays the default, so a patient token is rejected on every staff endpoint and a
    /// staff token on every patient endpoint. Call after <c>AddStaffSecurity</c>, which binds the <c>Jwt</c> options.
    /// </summary>
    public static IServiceCollection AddPatientSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication().AddJwtBearer(Scheme);
        services.AddOptions<JwtBearerOptions>(Scheme).Configure<IOptions<StaffTokenOptions>>((jwt, tokenOptions) =>
        {
            var o = tokenOptions.Value;
            jwt.MapInboundClaims = false;
            jwt.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = o.Issuer,
                ValidAudience = PatientTokenDefaults.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "sub"
            };
        });

        services.AddAuthorization(PatientPolicies.Configure);
        return services;
    }
}
