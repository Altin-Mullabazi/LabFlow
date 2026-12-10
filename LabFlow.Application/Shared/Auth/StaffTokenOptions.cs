namespace LabFlow.Application.Shared.Auth;

/// <summary>
/// Settings of the staff token, bound from the <c>Jwt</c> configuration section. <see cref="Key"/> comes from
/// user-secrets or the environment, never from source code. Shared by the issuer (Infrastructure) and the
/// validator (Api.Security), so both always use the same values.
/// </summary>
public sealed class StaffTokenOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Minimum key length in characters (HMAC-SHA256 needs at least 256 bits).</summary>
    public const int MinimumKeyLength = 32;

    public string Key { get; set; } = string.Empty;

    public string Issuer { get; set; } = "LabFlow";

    public string Audience { get; set; } = "LabFlow.Staff";

    /// <summary>Lifetime of a token. There is no refresh token: after it expires the user logs in again.</summary>
    public int LifetimeMinutes { get; set; } = 15;
}
