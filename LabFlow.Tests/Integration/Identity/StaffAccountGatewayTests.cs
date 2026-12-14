using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Integration.Identity;

/// <summary>Staff accounts on ASP.NET Core Identity and a real PostgreSQL (DDD 0.7).</summary>
[Collection(PostgreSqlCollection.Name)]
public class StaffAccountGatewayTests
{
    private const string Password = "Correct-Pass-1";

    private sealed class FixedRoleReader : IEmployeeRoleReader
    {
        public string? Role { get; set; }
        public Task<string?> GetRole(int employeeId) => Task.FromResult(Role);
    }

    private readonly PostgreSqlFixture _db;
    private readonly FixedRoleReader _roles = new();

    public StaffAccountGatewayTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_created_account_accepts_its_password_and_stores_only_a_hash()
    {
        var (gateway, employeeId, email) = await NewAccount();

        var result = await gateway.CheckCredentials(email, Password);

        Assert.Equal(CredentialCheckResult.Success(employeeId), result);
        await using var ctx = _db.NewContext();
        var user = await ctx.Users.SingleAsync(u => u.EmployeeId == employeeId);
        Assert.NotEqual(Password, user.PasswordHash);
    }

    [Fact]
    public async Task A_wrong_password_fails_and_five_failures_lock_the_account()
    {
        var (gateway, _, email) = await NewAccount();

        for (var i = 1; i < StaffAccountsRegistration.MaxFailedAccessAttempts; i++)
        {
            Assert.Equal(CredentialCheckStatus.InvalidCredentials, (await gateway.CheckCredentials(email, "wrong")).Status);
        }

        Assert.Equal(CredentialCheckStatus.LockedOut, (await gateway.CheckCredentials(email, "wrong")).Status);
        // While locked out even the correct password is refused.
        Assert.Equal(CredentialCheckStatus.LockedOut, (await gateway.CheckCredentials(email, Password)).Status);
    }

    [Fact]
    public async Task A_deactivated_account_is_reported_only_after_a_correct_password()
    {
        var (gateway, employeeId, email) = await NewAccount();

        await gateway.SetActive(employeeId, false);

        Assert.Equal(CredentialCheckStatus.InvalidCredentials, (await gateway.CheckCredentials(email, "wrong")).Status);
        Assert.Equal(CredentialCheckStatus.Inactive, (await gateway.CheckCredentials(email, Password)).Status);
        Assert.False((await gateway.GetAccountState(employeeId))!.IsActive);
    }

    [Fact]
    public async Task Account_state_has_permissions_from_Identity_and_the_role_from_the_role_reader()
    {
        var (gateway, employeeId, _) = await NewAccount();
        _roles.Role = Roles.Technician;

        await gateway.SetPermission(employeeId, Permissions.CanReopenAnalysis, granted: true);
        await gateway.SetPermission(employeeId, Permissions.CanReopenAnalysis, granted: true); // idempotent
        var granted = await gateway.GetAccountState(employeeId);

        await gateway.SetPermission(employeeId, Permissions.CanReopenAnalysis, granted: false);
        var revoked = await gateway.GetAccountState(employeeId);

        Assert.Equal([Permissions.CanReopenAnalysis], granted!.Permissions);
        Assert.Equal(Roles.Technician, granted.Role);
        Assert.True(granted.IsActive);
        Assert.Empty(revoked!.Permissions);
        Assert.Null(await gateway.GetAccountState(int.MaxValue));
    }

    [Fact]
    public async Task A_second_account_for_the_same_employee_or_email_is_a_conflict()
    {
        var (gateway, employeeId, email) = await NewAccount();

        await Assert.ThrowsAsync<ConflictException>(() => gateway.CreateAccount(employeeId, NewEmail(), Password));
        var otherEmployeeId = await NewEmployeeId();
        await Assert.ThrowsAsync<ConflictException>(() => gateway.CreateAccount(otherEmployeeId, email, Password));
    }

    [Fact]
    public async Task An_account_for_an_employee_that_does_not_exist_is_a_conflict()
    {
        using var scope = Services().CreateScope();

        await Assert.ThrowsAsync<ConflictException>(() => Gateway(scope).CreateAccount(int.MaxValue, NewEmail(), Password));
    }

    [Fact]
    public async Task ChangePassword_checks_the_current_password_and_replaces_it()
    {
        var (gateway, employeeId, email) = await NewAccount();

        Assert.Equal(PasswordChangeStatus.WrongCurrentPassword, (await gateway.ChangePassword(employeeId, "wrong", "New-Pass-123")).Status);
        Assert.Equal(PasswordChangeStatus.InvalidNewPassword, (await gateway.ChangePassword(employeeId, Password, "short")).Status);
        Assert.Equal(PasswordChangeStatus.Succeeded, (await gateway.ChangePassword(employeeId, Password, "New-Pass-123")).Status);

        Assert.Equal(CredentialCheckStatus.Succeeded, (await gateway.CheckCredentials(email, "New-Pass-123")).Status);
        Assert.Equal(CredentialCheckStatus.InvalidCredentials, (await gateway.CheckCredentials(email, Password)).Status);
    }

    [Fact]
    public async Task The_administrator_seed_creates_the_account_once_from_configuration()
    {
        using var scope = Services().CreateScope();
        var employeeId = await NewEmployeeId();
        var email = NewEmail();
        var configured = new StaffAdministratorSeeder(Gateway(scope), Config(email, Password));
        var unconfigured = new StaffAdministratorSeeder(Gateway(scope), Config(null, null));

        Assert.False(await unconfigured.Seed(employeeId));
        Assert.True(await configured.Seed(employeeId));
        Assert.False(await configured.Seed(employeeId));
        Assert.Equal(CredentialCheckStatus.Succeeded, (await Gateway(scope).CheckCredentials(email, Password)).Status);
    }

    [Fact]
    public void Identity_tables_are_snake_case_with_a_unique_employee_id_referencing_employee()
    {
        using var ctx = _db.NewContext();
        var script = ctx.Database.GenerateCreateScript();

        Assert.Contains("CREATE TABLE staff_users", script);
        Assert.Contains("CREATE TABLE staff_user_claims", script);
        Assert.Contains("CREATE UNIQUE INDEX ix_staff_users_employee_id ON staff_users (employee_id);", script);
        Assert.Contains("CREATE UNIQUE INDEX ix_staff_users_normalized_email", script);
        Assert.Contains("CONSTRAINT fk_staff_users_employee_employee_id FOREIGN KEY (employee_id) REFERENCES employee (id) ON DELETE RESTRICT", script);
        // Identity stores no roles: the role comes from Employee.Role.
        Assert.DoesNotMatch(@"CREATE TABLE \w*role", script);
    }

    private async Task<(IStaffAccountGateway Gateway, int EmployeeId, string Email)> NewAccount()
    {
        var gateway = Gateway(Services().CreateScope());
        var employeeId = await NewEmployeeId();
        var email = NewEmail();
        await gateway.CreateAccount(employeeId, email, Password);
        return (gateway, employeeId, email);
    }

    private ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddStaffAccounts(new ConfigurationBuilder().Build());
        services.AddSingleton<IEmployeeRoleReader>(_roles);
        return services.BuildServiceProvider();
    }

    private static IStaffAccountGateway Gateway(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>();

    private static IConfiguration Config(string? email, string? password) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Admin:Email"] = email, ["Admin:Password"] = password })
            .Build();

    /// <summary>A real employee: staff_users.employee_id has a foreign key to employee.</summary>
    private Task<int> NewEmployeeId() => TestEmployees.Create(_db);

    private static string NewEmail() => $"staff-{Guid.NewGuid():N}@labflow.test";
}
