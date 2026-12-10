using System.Text;
using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LabFlow.Api.Security;

public static class StaffSecurity
{
    public const string Scheme = JwtBearerDefaults.AuthenticationScheme;

    /// <summary>
    /// Staff authentication and authorization (DDD 0.7, D13): JWT bearer with the <c>Jwt</c> options
    /// (<c>Jwt:Key</c> from user-secrets; the app does not start without a valid key), account state loaded on
    /// every request, <see cref="ICurrentUser"/>, role and permission policies, and <see cref="StaffAuthService"/>.
    /// The Identity side (<c>AddStaffAccounts</c>) is registered by the composition root.
    /// </summary>
    public static IServiceCollection AddStaffSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StaffTokenOptions>()
            .Bind(configuration.GetSection(StaffTokenOptions.SectionName))
            .Validate(o => o.Key.Length >= StaffTokenOptions.MinimumKeyLength,
                $"Jwt:Key must be set (user-secrets or environment) and have at least {StaffTokenOptions.MinimumKeyLength} characters.")
            .Validate(o => o.LifetimeMinutes > 0, "Jwt:LifetimeMinutes must be positive.")
            .ValidateOnStart();

        services.AddAuthentication(Scheme).AddJwtBearer(Scheme);
        services.AddOptions<JwtBearerOptions>(Scheme).Configure<IOptions<StaffTokenOptions>>((jwt, tokenOptions) =>
        {
            var o = tokenOptions.Value;
            jwt.MapInboundClaims = false; // keep "sub" as it is in the token
            jwt.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = o.Issuer,
                ValidAudience = o.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = StaffClaims.Subject,
                RoleClaimType = StaffClaims.Role
            };
            jwt.Events = new JwtBearerEvents { OnTokenValidated = StaffAccountLoader.OnTokenValidated };
        });

        services.AddRouting(); // the authorization policy cache needs the endpoint data source
        services.AddAuthorization(StaffPolicies.Configure);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<StaffAuthService>();
        return services;
    }
}
