using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>Patients. Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.</summary>
public interface IPatientRepository
{
    Task<Patient?> GetById(int id);

    Task<Patient?> FindByPersonalNumber(string personalNumber);

    Task Add(Patient patient);
}
