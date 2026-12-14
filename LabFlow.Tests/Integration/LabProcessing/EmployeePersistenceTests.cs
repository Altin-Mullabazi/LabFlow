using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>The Employee aggregate, its repository and the role reader on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class EmployeePersistenceTests
{
    private readonly PostgreSqlFixture _db;

    public EmployeePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task An_employee_is_saved_and_read_back_through_the_repository()
    {
        var personalNumber = TestEmployees.NewPersonalNumber();
        var email = TestEmployees.NewEmail();
        int id;
        using (var scope = Scope())
        {
            var employee = Employee.Create(personalNumber, "Arta Krasniqi", email, EmployeeRole.LabEmployee, "Hematology");
            await Repository(scope).Add(employee);
            await UnitOfWork((TestDbContext)scope.ServiceProvider.GetRequiredService<LabFlowDbContext>()).SaveChanges();
            id = employee.Id;
        }

        using var read = Scope();
        var byId = await Repository(read).GetById(id);
        var byNumber = await Repository(read).FindByPersonalNumber(" " + personalNumber + " ");
        var all = await Repository(read).List();

        Assert.NotNull(byId);
        Assert.Equal("Arta Krasniqi", byId.FullName);
        Assert.Equal(email, byId.Email);
        Assert.Equal(EmployeeRole.LabEmployee, byId.Role);
        Assert.Equal("Hematology", byId.Specialization);
        Assert.Equal(0, byId.Version);
        Assert.Equal(id, byNumber!.Id);
        Assert.Contains(all, e => e.Id == id);
        Assert.Null(await Repository(read).GetById(int.MaxValue));
        Assert.Null(await Repository(read).FindByPersonalNumber("does-not-exist"));
    }

    [Fact]
    public async Task A_duplicate_personal_number_is_a_conflict()
    {
        var personalNumber = TestEmployees.NewPersonalNumber();
        await Save(Employee.Create(personalNumber, "First", TestEmployees.NewEmail(), EmployeeRole.Technician));

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Employee.Create(personalNumber, "Second", TestEmployees.NewEmail(), EmployeeRole.Technician)));
    }

    [Fact]
    public async Task A_duplicate_email_is_a_conflict_regardless_of_letter_case()
    {
        var email = TestEmployees.NewEmail();
        await Save(Employee.Create(TestEmployees.NewPersonalNumber(), "First", email, EmployeeRole.Technician));

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Employee.Create(TestEmployees.NewPersonalNumber(), "Second", email.ToUpperInvariant(), EmployeeRole.Technician)));
    }

    [Fact]
    public async Task The_role_reader_returns_the_current_role_as_in_Roles_or_null()
    {
        var id = await TestEmployees.Create(_db, EmployeeRole.Technician);

        using (var scope = Scope())
        {
            Assert.Equal(Roles.Technician, await Reader(scope).GetRole(id));
            Assert.Null(await Reader(scope).GetRole(int.MaxValue));
        }

        await using (var ctx = _db.NewContext())
        {
            var employee = (await ctx.FindAsync<Employee>(id))!;
            employee.ChangeRole(EmployeeRole.Administrator);
            await UnitOfWork(ctx).SaveChanges();
            Assert.Equal(1, employee.Version);
        }

        using var after = Scope();
        Assert.Equal(Roles.Administrator, await Reader(after).GetRole(id));
    }

    private async Task Save(Employee employee)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(employee);
        await UnitOfWork(ctx).SaveChanges();
    }

    private IServiceScope Scope()
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddLabProcessingInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static IEmployeeRepository Repository(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IEmployeeRepository>();

    private static IEmployeeRoleReader Reader(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IEmployeeRoleReader>();
}
