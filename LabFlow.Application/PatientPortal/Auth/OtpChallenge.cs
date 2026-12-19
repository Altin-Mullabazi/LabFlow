using LabFlow.Application.PatientPortal.Ports;

namespace LabFlow.Application.PatientPortal.Auth;

/// <summary>
/// One one-time password sent to a subject (DDD 1.4, 1.7). The code itself is never stored, only its salted hash.
/// This class only describes the challenge and answers questions about it: counting failed attempts and consuming it
/// change the database atomically and are done only by <see cref="IOtpStore"/>, never by setting properties here.
/// Not an aggregate root: it has no Version and is not saved through the unit of work.
/// </summary>
public sealed class OtpChallenge
{
    public const int SubjectMaxLength = 50;

    private OtpChallenge() { }

    public int Id { get; private set; }

    public OtpPurpose Purpose { get; private set; }

    /// <summary>Who the code was sent for, as text (personal number or patient id; the caller decides).</summary>
    public string Subject { get; private set; } = null!;

    /// <summary>Base64 HMAC-SHA-256 of the code, keyed with <see cref="Salt"/>.</summary>
    public string Hash { get; private set; } = null!;

    /// <summary>Base64 random salt of this challenge.</summary>
    public string Salt { get; private set; } = null!;

    public DateTime CreatedAt { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public int FailedAttempts { get; private set; }

    public DateTime? ConsumedAt { get; private set; }

    public DateTime? LockedUntil { get; private set; }

    public static OtpChallenge Create(OtpPurpose purpose, string subject, string hash, string salt, DateTime now, OtpOptions o)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        ArgumentException.ThrowIfNullOrWhiteSpace(salt);
        if (!Enum.IsDefined(purpose))
        {
            throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unknown OTP purpose.");
        }

        var trimmed = subject.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, SubjectMaxLength, nameof(subject));

        return new OtpChallenge
        {
            Purpose = purpose,
            Subject = trimmed,
            Hash = hash,
            Salt = salt,
            CreatedAt = now,
            ExpiresAt = now + o.Lifetime,
            FailedAttempts = 0,
            ConsumedAt = null,
            LockedUntil = null
        };
    }

    /// <summary>
    /// Not expired, not consumed and not locked. The challenge expires AT <see cref="ExpiresAt"/>: at that instant it
    /// is no longer active (the store uses the same rule, <c>expires_at &gt; now</c>). A lock ends at
    /// <see cref="LockedUntil"/>.
    /// </summary>
    public bool IsActive(DateTime now) =>
        now < ExpiresAt && ConsumedAt is null && (LockedUntil is null || LockedUntil <= now);

    /// <summary>Whether the code is the one of this challenge. No side effects: nothing is counted here.</summary>
    public bool Matches(string code, IOtpHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        return !string.IsNullOrEmpty(code) && hasher.Verify(code, Salt, Hash);
    }
}
