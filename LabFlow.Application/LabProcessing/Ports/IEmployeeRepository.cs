using LabFlow.Domain.LabProcessing.Entities;

namespace LabFlow.Application.LabProcessing.Ports;

/// <summary>Employees. Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.</summary>
public interface IEmployeeRepository
{
    Task<Employee?> GetById(int id);

    Task<Employee?> FindByPersonalNumber(string personalNumber);

    /// <summary>The employee with this email, compared trimmed and in lower case (as Employee stores it).</summary>
    Task<Employee?> FindByEmail(string email);

    /// <summary>All employees, ordered by full name.</summary>
    Task<IReadOnlyList<Employee>> List();

    Task Add(Employee employee);
}
