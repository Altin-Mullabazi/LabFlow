using System.Security.Cryptography;
using System.Text;
using LabFlow.Application.PatientPortal.Ports;

namespace LabFlow.Infrastructure.PatientPortal.Otp;

/// <summary>
/// HMAC-SHA-256 of the code, keyed with a random 16-byte salt per challenge; salts and hashes are base64. Hashes are
/// compared with <see cref="CryptographicOperations.FixedTimeEquals"/>, so the time does not reveal how much matched.
/// </summary>
internal sealed class OtpHasher : IOtpHasher
{
    private const int SaltBytes = 16;

    public string NewSalt() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(SaltBytes));

    public string Hash(string code, string salt) => Convert.ToBase64String(Compute(code, salt));

    public bool Verify(string code, string salt, string hash)
    {
        byte[] expected;
        try
        {
            expected = Convert.FromBase64String(hash);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Compute(code, salt), expected);
    }

    private static byte[] Compute(string code, string salt)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentException.ThrowIfNullOrEmpty(salt);
        return HMACSHA256.HashData(Convert.FromBase64String(salt), Encoding.UTF8.GetBytes(code));
    }
}
