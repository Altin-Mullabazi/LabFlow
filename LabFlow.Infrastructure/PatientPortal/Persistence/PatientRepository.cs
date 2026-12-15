using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

internal sealed class PatientRepository : IPatientRepository
{
    private readonly LabFlowDbContext _db;

    public PatientRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<Patient?> GetById(int id) =>
        _db.Set<Patient>().SingleOrDefaultAsync(p => p.Id == id);

    public Task<Patient?> FindByPersonalNumber(string personalNumber) =>
        _db.Set<Patient>().SingleOrDefaultAsync(p => p.PersonalNumber == personalNumber.Trim());

    public Task Add(Patient patient)
    {
        _db.Set<Patient>().Add(patient);
        return Task.CompletedTask;
    }
}
