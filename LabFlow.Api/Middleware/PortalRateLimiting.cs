using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace LabFlow.Api.Middleware;

/// <summary>
/// Rate limiting of the anonymous patient portal endpoints (OTP request and verification; SAD 5.2, S1):
/// a fixed window per client IP. Values come from the <c>RateLimiting:Portal</c> configuration section.
/// Controllers opt in with <c>[EnableRateLimiting(PortalRateLimiting.PolicyName)]</c>; a rejected request gets 429.
/// </summary>
public static class PortalRateLimiting
{
    public const string PolicyName = "Portal";
    public const string ConfigurationSection = "RateLimiting:Portal";

    public static IServiceCollection AddPortalRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(ConfigurationSection).Get<PortalRateLimitOptions>() ?? new PortalRateLimitOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.PermitLimit, 1, $"{ConfigurationSection}:PermitLimit");
        ArgumentOutOfRangeException.ThrowIfLessThan(options.WindowSeconds, 1, $"{ConfigurationSection}:WindowSeconds");

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(PolicyName, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = options.PermitLimit,
                        Window = TimeSpan.FromSeconds(options.WindowSeconds),
                        QueueLimit = 0
                    }));
        });
        return services;
    }
}

public sealed class PortalRateLimitOptions
{
    public int PermitLimit { get; set; } = 5;

    public int WindowSeconds { get; set; } = 60;
}
