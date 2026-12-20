namespace LabFlow.Application.PatientPortal.Auth;

/// <summary>
/// What the patient token issuer (Infrastructure) and its validator (Api) agree on. The key and issuer are those of the
/// staff token (<c>Jwt</c> section); the different audience keeps the two tokens apart.
/// </summary>
public static class PatientTokenDefaults
{
    public const string Audience = "LabFlow.Patient";

    /// <summary>Claim type of the caller kind; the same claim type staff principals carry.</summary>
    public const string KindClaim = "labflow:kind";

    public const string Kind = "Patient";
}
