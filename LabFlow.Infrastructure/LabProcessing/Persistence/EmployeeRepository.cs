using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

internal sealed class EmployeeRepository : IEmployeeRepository
{
    private readonly LabFlowDbContext _db;

    public EmployeeRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<Employee?> GetById(int id) =>
        _db.Set<Employee>().SingleOrDefaultAsync(e => e.Id == id);

    public Task<Employee?> FindByPersonalNumber(string personalNumber) =>
        _db.Set<Employee>().SingleOrDefaultAsync(e => e.PersonalNumber == personalNumber.Trim());

    public Task<Employee?> FindByEmail(string email)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return _db.Set<Employee>().SingleOrDefaultAsync(e => e.Email == normalized);
    }

    public async Task<IReadOnlyList<Employee>> List() =>
        await _db.Set<Employee>().OrderBy(e => e.FullName).ThenBy(e => e.Id).ToListAsync();

    public Task Add(Employee employee)
    {
        _db.Set<Employee>().Add(employee);
        return Task.CompletedTask;
    }
}
