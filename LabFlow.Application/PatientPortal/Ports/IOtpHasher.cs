namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>Salted hashing of one-time passwords; the code itself is never stored.</summary>
public interface IOtpHasher
{
    /// <summary>A new random salt, base64.</summary>
    string NewSalt();

    /// <summary>The hash of the code with the salt, base64.</summary>
    string Hash(string code, string salt);

    /// <summary>Whether the code with the salt gives the hash; compared in constant time.</summary>
    bool Verify(string code, string salt, string hash);
}
