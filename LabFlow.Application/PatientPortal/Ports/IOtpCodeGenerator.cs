namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>One-time password codes from a cryptographic random generator.</summary>
public interface IOtpCodeGenerator
{
    /// <summary>A code of exactly <c>OtpOptions.CodeLength</c> digits; leading zeros are allowed.</summary>
    string Generate();
}
