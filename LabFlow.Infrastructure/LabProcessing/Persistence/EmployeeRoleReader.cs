using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

/// <summary>
/// Reads <c>Employee.Role</c>, the only source of the role, for staff authorization (read on every request).
/// Returns the role name as in <see cref="Roles"/>, or null if the employee does not exist.
/// </summary>
internal sealed class EmployeeRoleReader : IEmployeeRoleReader
{
    private readonly LabFlowDbContext _db;

    public EmployeeRoleReader(LabFlowDbContext db)
    {
        _db = db;
    }

    public async Task<string?> GetRole(int employeeId)
    {
        var role = await _db.Set<Employee>()
            .Where(e => e.Id == employeeId)
            .Select(e => (EmployeeRole?)e.Role)
            .SingleOrDefaultAsync();

        return role?.ToString();
    }
}
