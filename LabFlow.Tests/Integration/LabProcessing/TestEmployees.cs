using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Tests.Integration.Concurrency;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>Creates real employees with unique personal numbers and emails, for tests that need one.</summary>
public static class TestEmployees
{
    public static string NewPersonalNumber() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();

    public static string NewEmail() => $"employee-{Guid.NewGuid():N}@labflow.test";

    public static Employee New(EmployeeRole role = EmployeeRole.Technician) =>
        Employee.Create(NewPersonalNumber(), "Test Employee", NewEmail(), role);

    public static async Task<int> Create(PostgreSqlFixture db, EmployeeRole role = EmployeeRole.Technician)
    {
        await using var ctx = db.NewContext();
        var employee = New(role);
        ctx.Add(employee);
        await UnitOfWork(ctx).SaveChanges();
        return employee.Id;
    }
}
