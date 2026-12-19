namespace LabFlow.Application.PatientPortal.Auth;

/// <summary>What a one-time password is for. Codes of one purpose are never accepted for the other.</summary>
public enum OtpPurpose
{
    PortalLogin,
    PhoneVerification
}
