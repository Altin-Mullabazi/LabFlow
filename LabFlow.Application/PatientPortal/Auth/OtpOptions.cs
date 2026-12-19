namespace LabFlow.Application.PatientPortal.Auth;

/// <summary>
/// Limits of one-time passwords (DDD 1.7). A plain class, so Application needs no Microsoft.Extensions.Options;
/// the defaults are the security rules of the portal.
/// </summary>
public sealed class OtpOptions
{
    /// <summary>How long a challenge can be used.</summary>
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Number of digits of a code.</summary>
    public int CodeLength { get; init; } = 6;

    /// <summary>Failed attempts after which a challenge is locked.</summary>
    public int MaxFailedAttempts { get; init; } = 5;

    /// <summary>How long a challenge stays locked after the last allowed failed attempt.</summary>
    public TimeSpan LockDuration { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Minimum time between two codes sent to the same subject.</summary>
    public TimeSpan MinResendInterval { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Maximum number of codes requested for the same subject and purpose in one hour.</summary>
    public int MaxRequestsPerHour { get; init; } = 3;
}
