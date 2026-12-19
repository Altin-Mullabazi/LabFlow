using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using Xunit;

namespace LabFlow.Tests.Application.PatientPortal;

public class OtpChallengeTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
    private static readonly OtpOptions Options = new();

    private static OtpChallenge New(DateTime? now = null) =>
        OtpChallenge.Create(OtpPurpose.PortalLogin, "1234567890", "hash-of-123456", "salt", now ?? Now, Options);

    [Fact]
    public void OtpOptions_has_the_security_defaults()
    {
        Assert.Equal((TimeSpan.FromMinutes(5), 6, 5, TimeSpan.FromMinutes(15), TimeSpan.FromSeconds(60), 3),
            (Options.Lifetime, Options.CodeLength, Options.MaxFailedAttempts, Options.LockDuration, Options.MinResendInterval,
             Options.MaxRequestsPerHour));
    }

    [Fact]
    public void Create_sets_the_expiry_from_the_lifetime_and_starts_with_no_attempts_no_consumption_and_no_lock()
    {
        var challenge = OtpChallenge.Create(OtpPurpose.PhoneVerification, " 42 ", "h", "s", Now,
            new OtpOptions { Lifetime = TimeSpan.FromMinutes(2) });

        Assert.Equal((0, OtpPurpose.PhoneVerification, "42", "h", "s", Now, Now.AddMinutes(2)),
            (challenge.Id, challenge.Purpose, challenge.Subject, challenge.Hash, challenge.Salt, challenge.CreatedAt, challenge.ExpiresAt));
        Assert.Equal((0, (DateTime?)null, (DateTime?)null), (challenge.FailedAttempts, challenge.ConsumedAt, challenge.LockedUntil));
    }

    [Theory]
    [InlineData("", "h", "s")]
    [InlineData("  ", "h", "s")]
    [InlineData("42", "", "s")]
    [InlineData("42", "h", " ")]
    [InlineData(null, "h", "s")]
    [InlineData("42", null, "s")]
    [InlineData("42", "h", null)]
    public void Create_rejects_an_empty_subject_hash_or_salt(string? subject, string? hash, string? salt)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            OtpChallenge.Create(OtpPurpose.PortalLogin, subject!, hash!, salt!, Now, Options));
    }

    [Fact]
    public void A_new_challenge_is_active_until_just_before_its_expiry_and_not_at_it()
    {
        var challenge = New();

        Assert.True(challenge.IsActive(Now));
        Assert.True(challenge.IsActive(challenge.ExpiresAt.AddTicks(-1)));
        Assert.False(challenge.IsActive(challenge.ExpiresAt)); // expires AT ExpiresAt, like the store (expires_at > now)
        Assert.False(challenge.IsActive(challenge.ExpiresAt.AddSeconds(1)));
    }

    [Fact]
    public void A_consumed_challenge_is_not_active()
    {
        var challenge = New();
        SetProperty(challenge, nameof(OtpChallenge.ConsumedAt), Now);

        Assert.False(challenge.IsActive(Now.AddSeconds(1)));
    }

    [Fact]
    public void A_locked_challenge_is_not_active_until_the_lock_ends()
    {
        var challenge = New();
        SetProperty(challenge, nameof(OtpChallenge.LockedUntil), Now.AddMinutes(1));

        Assert.False(challenge.IsActive(Now));
        Assert.True(challenge.IsActive(Now.AddMinutes(1))); // the lock ends at LockedUntil
    }

    [Fact]
    public void Matches_compares_only_through_the_hasher_and_has_no_side_effects()
    {
        var hasher = new RecordingHasher();
        var challenge = New();

        Assert.True(challenge.Matches("123456", hasher));
        Assert.False(challenge.Matches("654321", hasher));
        Assert.False(challenge.Matches("", hasher));

        Assert.Equal([("123456", "salt", "hash-of-123456"), ("654321", "salt", "hash-of-123456")], hasher.Verified);
        Assert.Equal((0, (DateTime?)null, (DateTime?)null), (challenge.FailedAttempts, challenge.ConsumedAt, challenge.LockedUntil));
        Assert.True(challenge.IsActive(Now));
    }

    // The state is changed only by the store; the tests set it like EF would when loading a row.
    private static void SetProperty(OtpChallenge challenge, string name, object value) =>
        typeof(OtpChallenge).GetProperty(name)!.SetValue(challenge, value);

    private sealed class RecordingHasher : IOtpHasher
    {
        public List<(string Code, string Salt, string Hash)> Verified { get; } = [];

        public string NewSalt() => "salt";

        public string Hash(string code, string salt) => "hash-of-" + code;

        public bool Verify(string code, string salt, string hash)
        {
            Verified.Add((code, salt, hash));
            return Hash(code, salt) == hash;
        }
    }
}
