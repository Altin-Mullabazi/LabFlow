namespace LabFlow.Application.PatientPortal.Queries;

/// <summary>Read-only access to patients for other modules (Lab Processing).</summary>
public interface IPatientQuery
{
    /// <summary>The patient, or null if there is no patient with that id.</summary>
    Task<PatientInfo?> GetPatient(int patientId);
}
