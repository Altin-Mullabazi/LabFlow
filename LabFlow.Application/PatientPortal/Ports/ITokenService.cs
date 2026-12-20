using LabFlow.Application.PatientPortal.Dtos;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>Issues the short-lived token of a patient who logged in with a one-time password.</summary>
public interface ITokenService
{
    AuthToken IssuePatientToken(int patientId, TimeSpan lifetime);
}
