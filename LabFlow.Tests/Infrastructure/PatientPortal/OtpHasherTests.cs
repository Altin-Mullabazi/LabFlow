using LabFlow.Application.PatientPortal.Ports;
using Xunit;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

public class OtpHasherTests
{
    private readonly IOtpHasher _hasher = OtpServices.Get<IOtpHasher>();

    [Fact]
    public void The_same_code_and_salt_verifies()
    {
        var salt = _hasher.NewSalt();
        var hash = _hasher.Hash("012345", salt);

        Assert.True(_hasher.Verify("012345", salt, hash));
        Assert.Equal(32, Convert.FromBase64String(hash).Length); // HMAC-SHA-256
    }

    [Fact]
    public void A_wrong_code_or_salt_fails()
    {
        var salt = _hasher.NewSalt();
        var hash = _hasher.Hash("012345", salt);

        Assert.False(_hasher.Verify("012346", salt, hash));
        Assert.False(_hasher.Verify("", salt, hash));
        Assert.False(_hasher.Verify("012345", _hasher.NewSalt(), hash));
    }

    [Fact]
    public void The_same_code_with_different_salts_gives_different_hashes()
    {
        Assert.NotEqual(_hasher.Hash("123456", _hasher.NewSalt()), _hasher.Hash("123456", _hasher.NewSalt()));
    }

    [Fact]
    public void Verify_rejects_a_tampered_or_malformed_hash()
    {
        var salt = _hasher.NewSalt();
        var bytes = Convert.FromBase64String(_hasher.Hash("123456", salt));
        bytes[^1] ^= 1;

        Assert.False(_hasher.Verify("123456", salt, Convert.ToBase64String(bytes)));
        Assert.False(_hasher.Verify("123456", salt, Convert.ToBase64String(bytes[..^1])));
        Assert.False(_hasher.Verify("123456", salt, "not base64!"));
    }

    [Fact]
    public void NewSalt_is_16_random_bytes_and_differs_each_time()
    {
        var salts = Enumerable.Range(0, 100).Select(_ => _hasher.NewSalt()).ToList();

        Assert.All(salts, s => Assert.Equal(16, Convert.FromBase64String(s).Length));
        Assert.Equal(salts.Count, salts.Distinct().Count());
    }
}
