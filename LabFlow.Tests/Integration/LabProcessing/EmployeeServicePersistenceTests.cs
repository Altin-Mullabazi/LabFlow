using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Application.Shared.Auth;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>EmployeeService with real Identity accounts on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class EmployeeServicePersistenceTests
{
    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public EmployeeServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task A_created_employee_can_log_in_with_the_temporary_password()
    {
        var email = TestEmployees.NewEmail();

        var created = await (await Admin()).CreateEmployee(TestEmployees.NewPersonalNumber(), "New Technician", email, EmployeeRole.Technician, null);

        var login = await Login(email, created.TemporaryPassword);
        Assert.True(login.Succeeded);
        Assert.Equal(created.EmployeeId, (await State(created.EmployeeId))!.EmployeeId);
    }

    [Fact]
    public async Task One_hundred_generated_passwords_are_all_accepted_by_the_Identity_password_policy()
    {
        using var scope = _scenario.Scope(0, Roles.Administrator);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<StaffUser>>();
        Assert.NotEmpty(users.PasswordValidators);

        var passwords = Enumerable.Range(0, 100).Select(_ => TemporaryPassword.Generate()).ToList();
        foreach (var password in passwords)
        {
            foreach (var validator in users.PasswordValidators)
            {
                var result = await validator.ValidateAsync(users, new StaffUser(), password);
                Assert.True(result.Succeeded, $"'{password}': {string.Join(" ", result.Errors.Select(e => e.Description))}");
            }
        }

        Assert.Equal(100, passwords.Distinct().Count());
    }

    [Fact]
    public async Task When_the_audit_fails_during_CreateEmployee_neither_the_employee_nor_the_account_remains()
    {
        var adminId = await TestEmployees.Create(_db, EmployeeRole.Administrator);
        var email = TestEmployees.NewEmail();
        var personalNumber = TestEmployees.NewPersonalNumber();

        using (var scope = _scenario.Scope(adminId, Roles.Administrator, _ => new FailingAuditLog()))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<EmployeeService>()
                .CreateEmployee(personalNumber, "Never Stored", email, EmployeeRole.Technician, null));
        }

        await using var check = _db.NewContext();
        Assert.False(await check.Set<Employee>().AnyAsync(e => e.PersonalNumber == personalNumber || e.Email == email));
        Assert.False(await check.Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public async Task A_deactivated_employee_cannot_log_in_until_activated_again()
    {
        var (employeeId, email, password) = await NewEmployee(EmployeeRole.Technician);

        await (await Admin()).DeactivateEmployee(employeeId);
        Assert.Equal(StaffLoginFailure.Inactive, (await Login(email, password)).Failure);
        Assert.False(await AdminGetIsActive(employeeId));

        await (await Admin()).ActivateEmployee(employeeId);
        Assert.True((await Login(email, password)).Succeeded);
        Assert.True(await AdminGetIsActive(employeeId));
    }

    [Fact]
    public async Task ChangeRole_is_seen_by_the_account_state()
    {
        var (employeeId, _, _) = await NewEmployee(EmployeeRole.Technician);
        Assert.Equal(Roles.Technician, (await State(employeeId))!.Role);

        await (await Admin()).ChangeRole(employeeId, EmployeeRole.LabEmployee);

        Assert.Equal(Roles.LabEmployee, (await State(employeeId))!.Role);
    }

    [Fact]
    public async Task After_an_email_change_the_new_email_logs_in_and_the_old_one_does_not()
    {
        var (employeeId, oldEmail, password) = await NewEmployee(EmployeeRole.LabEmployee);
        var newEmail = TestEmployees.NewEmail();

        await (await Admin()).UpdateEmployee(employeeId, "Renamed Employee", newEmail.ToUpperInvariant(), "Microbiology");

        Assert.True((await Login(newEmail, password)).Succeeded);
        Assert.Equal(StaffLoginFailure.InvalidCredentials, (await Login(oldEmail, password)).Failure);
        await using var check = _db.NewContext();
        var employee = await check.Set<Employee>().AsNoTracking().SingleAsync(e => e.Id == employeeId);
        Assert.Equal((newEmail, "Renamed Employee"), (employee.Email, employee.FullName));
    }

    [Fact]
    public async Task An_email_change_to_the_email_of_another_account_is_a_Conflict_and_changes_nothing()
    {
        var (employeeId, ownEmail, _) = await NewEmployee(EmployeeRole.LabEmployee);
        var (_, takenEmail, _) = await NewEmployee(EmployeeRole.LabEmployee);

        await Assert.ThrowsAsync<LabFlow.Application.Shared.Exceptions.ConflictException>(async () =>
            await (await Admin()).UpdateEmployee(employeeId, "Name", takenEmail, null));

        await using var check = _db.NewContext();
        Assert.Equal(ownEmail, (await check.Set<Employee>().AsNoTracking().SingleAsync(e => e.Id == employeeId)).Email);
    }

    [Fact]
    public async Task SetPermission_is_seen_by_the_account_state()
    {
        var (employeeId, _, _) = await NewEmployee(EmployeeRole.Technician);

        await (await Admin()).SetPermission(employeeId, Permissions.CanReopenAnalysis, true);
        Assert.Contains(Permissions.CanReopenAnalysis, (await State(employeeId))!.Permissions);
        Assert.True((await (await Admin()).GetEmployee(employeeId)).CanReopenAnalysis);

        await (await Admin()).SetPermission(employeeId, Permissions.CanReopenAnalysis, false);
        Assert.DoesNotContain(Permissions.CanReopenAnalysis, (await State(employeeId))!.Permissions);
    }

    /// <summary>An EmployeeService of a new administrator, in its own scope.</summary>
    private async Task<EmployeeService> Admin()
    {
        var adminId = await TestEmployees.Create(_db, EmployeeRole.Administrator);
        return _scenario.Service<EmployeeService>(adminId, Roles.Administrator);
    }

    private async Task<(int EmployeeId, string Email, string Password)> NewEmployee(EmployeeRole role)
    {
        var email = TestEmployees.NewEmail();
        CreatedEmployee created = await (await Admin()).CreateEmployee(TestEmployees.NewPersonalNumber(), "Test Employee", email, role, null);
        return (created.EmployeeId, email, created.TemporaryPassword);
    }

    private async Task<bool> AdminGetIsActive(int employeeId) => (await (await Admin()).GetEmployee(employeeId)).IsActive;

    private async Task<StaffLoginResult> Login(string email, string password)
    {
        using var scope = _scenario.Scope(0, Roles.Administrator);
        var auth = new StaffAuthService(scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>(), new FakeStaffTokenService());
        return await auth.Login(email, password);
    }

    private async Task<StaffAccountState?> State(int employeeId)
    {
        using var scope = _scenario.Scope(0, Roles.Administrator);
        return await scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>().GetAccountState(employeeId);
    }

    private sealed class FailingAuditLog : IAuditLog
    {
        public void Record(string action, string entityType, int? entityId, string? details = null) =>
            throw new InvalidOperationException("The audit log is not available.");
    }
}
