using LabFlow.Application.PatientPortal.Ports;

namespace LabFlow.Application.PatientPortal.Queries;

internal sealed class PatientQuery : IPatientQuery
{
    private readonly IPatientRepository _patients;

    public PatientQuery(IPatientRepository patients)
    {
        _patients = patients;
    }

    public async Task<PatientInfo?> GetPatient(int patientId)
    {
        var patient = await _patients.GetById(patientId);
        return patient is null
            ? null
            : new PatientInfo(
                patient.Id, patient.PersonalNumber, patient.FirstName, patient.LastName,
                patient.DateOfBirth, patient.Gender.ToString());
    }
}
