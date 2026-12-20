using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;
using LabFlow.Tests.Application.Shared.Auth;
using Xunit;

namespace LabFlow.Tests.Application.LabProcessing;

public class EmployeeServiceTests
{
    private const int AdminId = 1;
    private const int TechnicianId = 20;
    private const int NoAccountId = 40;

    private readonly Journal _journal = new();
    private readonly FakeEmployeeRepository _employees = new();
    private readonly FakeStaffAccountGateway _accounts = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;

    public EmployeeServiceTests()
    {
        _unitOfWork = new FakeUnitOfWork(_journal, _employees);
        _audit = new FakeAuditLog(_journal);

        _employees.Seed(AdminId, EmployeeRole.Administrator, "admin@labflow.test");
        _employees.Seed(TechnicianId, EmployeeRole.Technician, "tech@labflow.test");
        _employees.Seed(NoAccountId, EmployeeRole.LabEmployee, "noaccount@labflow.test");
        _accounts.Add(AdminId, "admin@labflow.test", "pw", Roles.Administrator);
        _accounts.Add(TechnicianId, "tech@labflow.test", "pw", Roles.Technician);
    }

    private EmployeeService Service(ICurrentUser user) => new(_employees, _accounts, _unitOfWork, user, _audit);

    private EmployeeService AsAdmin() => Service(FakeCurrentUser.Staff(AdminId, Roles.Administrator));

    public static TheoryData<string> NotAdministrators => new(Roles.LabEmployee, Roles.Technician, "Patient", "Anonymous");

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(42),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        _ => FakeCurrentUser.Staff(TechnicianId, who)
    };

    private void AssertNothingSaved()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
    }

    // Every operation requires an Administrator

    public static TheoryData<string, string> EveryOperationByNonAdministrators()
    {
        var data = new TheoryData<string, string>();
        foreach (var operation in new[] { "Create", "Update", "ChangeRole", "SetPermission", "Deactivate", "Activate", "Get", "List" })
        foreach (var who in new[] { Roles.LabEmployee, Roles.Technician, "Patient", "Anonymous" })
        {
            data.Add(operation, who);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryOperationByNonAdministrators))]
    public async Task Every_operation_is_forbidden_for_anyone_but_an_administrator(string operation, string who)
    {
        var service = Service(User(who));
        Func<Task> call = operation switch
        {
            "Create" => () => service.CreateEmployee("1234567890", "New Person", "new@labflow.test", EmployeeRole.Technician, null),
            "Update" => () => service.UpdateEmployee(TechnicianId, "Changed", "changed@labflow.test", null),
            "ChangeRole" => () => service.ChangeRole(TechnicianId, EmployeeRole.LabEmployee),
            "SetPermission" => () => service.SetPermission(TechnicianId, Permissions.CanReopenAnalysis, true),
            "Deactivate" => () => service.DeactivateEmployee(TechnicianId),
            "Activate" => () => service.ActivateEmployee(TechnicianId),
            "Get" => () => service.GetEmployee(TechnicianId),
            _ => () => service.ListEmployees()
        };

        await Assert.ThrowsAsync<ForbiddenException>(call);

        Assert.Empty(_journal.Entries);
        Assert.Equal(0, _accounts.StateReads);
        Assert.Empty(_accounts.EmailChanges);
        Assert.Equal(3, _employees.Saved.Count);
    }

    // CreateEmployee

    [Fact]
    public async Task CreateEmployee_creates_the_employee_and_its_account_with_a_temporary_password_in_one_transaction()
    {
        var created = await AsAdmin().CreateEmployee(" 1234567890 ", "New Person", " New@LabFlow.test ", EmployeeRole.Technician, "Hematology");

        var employee = _employees.Saved.Single(e => e.Id == created.EmployeeId);
        Assert.Equal(("1234567890", "New Person", "new@labflow.test", EmployeeRole.Technician, "Hematology"),
            (employee.PersonalNumber, employee.FullName, employee.Email, employee.Role, employee.Specialization));

        var account = _accounts.Get(created.EmployeeId);
        Assert.Equal("new@labflow.test", account.Email);
        Assert.Equal(created.TemporaryPassword, account.Password);
        Assert.True(account.IsActive);

        Assert.Equal(["Begin", "SaveChanges", $"Audit EmployeeCreated {created.EmployeeId}", "SaveChanges", "Commit"], _journal.Entries);
    }

    [Fact]
    public async Task CreateEmployee_returns_a_temporary_password_that_is_never_audited()
    {
        var created = await AsAdmin().CreateEmployee("1234567890", "New Person", "new@labflow.test", EmployeeRole.LabEmployee, null);

        Assert.Equal(TemporaryPassword.Length, created.TemporaryPassword.Length);
        Assert.Contains(created.TemporaryPassword, char.IsUpper);
        Assert.Contains(created.TemporaryPassword, char.IsLower);
        Assert.Contains(created.TemporaryPassword, char.IsDigit);
        Assert.Contains(created.TemporaryPassword, c => !char.IsLetterOrDigit(c));
        var entry = Assert.Single(_audit.Entries);
        Assert.DoesNotContain(created.TemporaryPassword, entry.Details ?? "");
        Assert.DoesNotContain(created.TemporaryPassword, string.Join("|", _journal.Entries));
    }

    [Fact]
    public async Task Two_created_employees_get_different_temporary_passwords()
    {
        var first = await AsAdmin().CreateEmployee("1111111111", "First Person", "first@labflow.test", EmployeeRole.LabEmployee, null);
        var second = await AsAdmin().CreateEmployee("2222222222", "Second Person", "second@labflow.test", EmployeeRole.LabEmployee, null);

        Assert.NotEqual(first.TemporaryPassword, second.TemporaryPassword);
    }

    [Fact]
    public async Task CreateEmployee_with_an_existing_personal_number_is_a_Conflict()
    {
        await Assert.ThrowsAsync<ConflictException>(() =>
            AsAdmin().CreateEmployee($"{TechnicianId:D10}", "New Person", "new@labflow.test", EmployeeRole.Technician, null));

        AssertNothingSaved();
        Assert.Equal(2, _accounts.Accounts.Count);
    }

    [Fact]
    public async Task CreateEmployee_with_an_existing_email_is_a_Conflict_ignoring_case_and_spaces()
    {
        await Assert.ThrowsAsync<ConflictException>(() =>
            AsAdmin().CreateEmployee("1234567890", "New Person", " TECH@labflow.test ", EmployeeRole.Technician, null));

        AssertNothingSaved();
    }

    [Theory]
    [InlineData("", "New Person", "new@labflow.test")]
    [InlineData("1234567890", " ", "new@labflow.test")]
    [InlineData("1234567890", "New Person", "not-an-email")]
    public async Task CreateEmployee_with_invalid_data_lets_the_DomainException_through(string personalNumber, string fullName, string email)
    {
        await Assert.ThrowsAsync<DomainException>(() =>
            AsAdmin().CreateEmployee(personalNumber, fullName, email, EmployeeRole.Technician, null));

        AssertNothingSaved();
    }

    [Fact]
    public async Task CreateEmployee_rolls_back_when_saving_fails()
    {
        _unitOfWork.FailWith = new ConflictException("duplicate");

        await Assert.ThrowsAsync<ConflictException>(() =>
            AsAdmin().CreateEmployee("1234567890", "New Person", "new@labflow.test", EmployeeRole.Technician, null));

        Assert.Equal("Rollback", _journal.Entries[^1]);
        Assert.Equal(2, _accounts.Accounts.Count);
    }

    // UpdateEmployee

    [Fact]
    public async Task UpdateEmployee_with_a_new_email_changes_the_account_login_too()
    {
        await AsAdmin().UpdateEmployee(TechnicianId, "Changed Name", " Changed@LabFlow.test ", "Biochemistry");

        var employee = _employees.Saved.Single(e => e.Id == TechnicianId);
        Assert.Equal(("Changed Name", "changed@labflow.test", "Biochemistry"), (employee.FullName, employee.Email, employee.Specialization));
        Assert.Equal([(TechnicianId, "changed@labflow.test")], _accounts.EmailChanges);
        Assert.Equal("changed@labflow.test", _accounts.Get(TechnicianId).Email);
        Assert.Equal(["Begin", $"Audit EmployeeUpdated {TechnicianId}", "SaveChanges", "Commit"], _journal.Entries);
    }

    [Fact]
    public async Task UpdateEmployee_without_an_email_change_does_not_touch_the_account()
    {
        await AsAdmin().UpdateEmployee(TechnicianId, "Changed Name", " TECH@labflow.test ", null);

        Assert.Equal("Changed Name", _employees.Saved.Single(e => e.Id == TechnicianId).FullName);
        Assert.Empty(_accounts.EmailChanges);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task UpdateEmployee_with_the_email_of_another_employee_is_a_Conflict()
    {
        await Assert.ThrowsAsync<ConflictException>(() => AsAdmin().UpdateEmployee(TechnicianId, "Name", "admin@labflow.test", null));

        Assert.Empty(_accounts.EmailChanges);
        AssertNothingSaved();
    }

    [Fact]
    public async Task UpdateEmployee_with_an_email_taken_by_another_account_is_a_Conflict_and_rolls_back()
    {
        _accounts.Add(99, "orphan@labflow.test", "pw");

        await Assert.ThrowsAsync<ConflictException>(() => AsAdmin().UpdateEmployee(TechnicianId, "Name", "orphan@labflow.test", null));

        Assert.Equal("Rollback", _journal.Entries[^1]);
    }

    [Fact]
    public async Task UpdateEmployee_of_an_employee_without_account_changes_only_the_employee()
    {
        await AsAdmin().UpdateEmployee(NoAccountId, "Name", "other@labflow.test", null);

        Assert.Equal("other@labflow.test", _employees.Saved.Single(e => e.Id == NoAccountId).Email);
        Assert.Empty(_accounts.EmailChanges);
    }

    [Fact]
    public async Task UpdateEmployee_of_a_missing_employee_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdmin().UpdateEmployee(999, "Name", "x@labflow.test", null));

        AssertNothingSaved();
    }

    [Fact]
    public async Task UpdateEmployee_with_invalid_data_lets_the_DomainException_through()
    {
        await Assert.ThrowsAsync<DomainException>(() => AsAdmin().UpdateEmployee(TechnicianId, "Name", "bad", null));

        AssertNothingSaved();
    }

    // ChangeRole

    [Fact]
    public async Task ChangeRole_changes_the_role_and_audits_the_old_and_new_role_names()
    {
        await AsAdmin().ChangeRole(TechnicianId, EmployeeRole.LabEmployee);

        Assert.Equal(EmployeeRole.LabEmployee, _employees.Saved.Single(e => e.Id == TechnicianId).Role);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(("EmployeeRoleChanged", nameof(Employee), (int?)TechnicianId, "Technician -> LabEmployee"),
            (entry.Action, entry.EntityType, entry.EntityId, entry.Details));
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task An_administrator_cannot_change_their_own_role()
    {
        await Assert.ThrowsAsync<DomainException>(() => AsAdmin().ChangeRole(AdminId, EmployeeRole.Technician));

        Assert.Equal(EmployeeRole.Administrator, _employees.Saved.Single(e => e.Id == AdminId).Role);
        AssertNothingSaved();
    }

    [Fact]
    public async Task ChangeRole_of_a_missing_employee_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdmin().ChangeRole(999, EmployeeRole.Technician));

        AssertNothingSaved();
    }

    // SetPermission

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetPermission_grants_or_revokes_and_audits_in_one_transaction(bool granted)
    {
        if (!granted) _accounts.Get(TechnicianId).Permissions.Add(Permissions.CanReopenAnalysis);

        await AsAdmin().SetPermission(TechnicianId, Permissions.CanReopenAnalysis, granted);

        Assert.Equal(granted, _accounts.Get(TechnicianId).Permissions.Contains(Permissions.CanReopenAnalysis));
        Assert.Equal(["Begin", $"Audit EmployeePermissionSet {TechnicianId}", "SaveChanges", "Commit"], _journal.Entries);
        Assert.Equal($"CanReopenAnalysis {(granted ? "granted" : "revoked")}", _audit.Entries[0].Details);
    }

    [Theory]
    [InlineData("CanDeleteEverything")]
    [InlineData("canreopenanalysis")]
    [InlineData("")]
    public async Task SetPermission_with_an_unknown_permission_is_a_ValidationException(string permission)
    {
        await Assert.ThrowsAsync<ValidationException>(() => AsAdmin().SetPermission(TechnicianId, permission, true));

        Assert.Empty(_accounts.Get(TechnicianId).Permissions);
        AssertNothingSaved();
    }

    [Fact]
    public async Task SetPermission_of_a_missing_employee_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdmin().SetPermission(999, Permissions.CanReopenAnalysis, true));

        AssertNothingSaved();
    }

    [Fact]
    public async Task SetPermission_for_an_employee_without_account_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdmin().SetPermission(NoAccountId, Permissions.CanReopenAnalysis, true));

        AssertNothingSaved();
    }

    // DeactivateEmployee / ActivateEmployee

    [Fact]
    public async Task DeactivateEmployee_deactivates_the_account_and_keeps_the_employee()
    {
        await AsAdmin().DeactivateEmployee(TechnicianId);

        Assert.False(_accounts.Get(TechnicianId).IsActive);
        Assert.Equal(EmployeeRole.Technician, _employees.Saved.Single(e => e.Id == TechnicianId).Role);
        Assert.Equal(["Begin", $"Audit EmployeeDeactivated {TechnicianId}", "SaveChanges", "Commit"], _journal.Entries);
    }

    [Fact]
    public async Task ActivateEmployee_activates_the_account()
    {
        _accounts.Get(TechnicianId).IsActive = false;

        await AsAdmin().ActivateEmployee(TechnicianId);

        Assert.True(_accounts.Get(TechnicianId).IsActive);
        Assert.Equal(["Begin", $"Audit EmployeeActivated {TechnicianId}", "SaveChanges", "Commit"], _journal.Entries);
    }

    [Fact]
    public async Task An_administrator_cannot_deactivate_their_own_account()
    {
        await Assert.ThrowsAsync<DomainException>(() => AsAdmin().DeactivateEmployee(AdminId));

        Assert.True(_accounts.Get(AdminId).IsActive);
        AssertNothingSaved();
    }

    [Fact]
    public async Task An_administrator_may_activate_their_own_account()
    {
        await AsAdmin().ActivateEmployee(AdminId);

        Assert.True(_accounts.Get(AdminId).IsActive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Activate_or_deactivate_a_missing_employee_is_NotFound(bool activate)
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            activate ? AsAdmin().ActivateEmployee(999) : AsAdmin().DeactivateEmployee(999));

        AssertNothingSaved();
    }

    // GetEmployee / ListEmployees

    [Fact]
    public async Task GetEmployee_returns_the_employee_with_the_account_state_without_side_effects()
    {
        _accounts.Get(TechnicianId).Permissions.Add(Permissions.CanReopenAnalysis);

        var detail = await AsAdmin().GetEmployee(TechnicianId);

        Assert.Equal(
            new EmployeeDetail(TechnicianId, $"{TechnicianId:D10}", "Test Employee", "tech@labflow.test", "Technician", null, true, true),
            detail);
        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task GetEmployee_without_account_is_inactive_and_without_permission()
    {
        var detail = await AsAdmin().GetEmployee(NoAccountId);

        Assert.False(detail.IsActive);
        Assert.False(detail.CanReopenAnalysis);
    }

    [Fact]
    public async Task GetEmployee_of_a_missing_employee_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdmin().GetEmployee(999));
    }

    [Fact]
    public async Task ListEmployees_takes_IsActive_and_CanReopenAnalysis_from_the_account_store()
    {
        _accounts.Get(TechnicianId).IsActive = false;
        _accounts.Get(AdminId).Permissions.Add(Permissions.CanReopenAnalysis);

        var list = await AsAdmin().ListEmployees();

        Assert.Equal(
            [(AdminId, true, true), (TechnicianId, false, false), (NoAccountId, false, false)],
            list.Select(d => (d.EmployeeId, d.IsActive, d.CanReopenAnalysis)));
        Assert.Empty(_journal.Entries);
    }

    // GetMyProfile

    [Theory]
    [InlineData(Roles.Administrator, AdminId)]
    [InlineData(Roles.Technician, TechnicianId)]
    [InlineData(Roles.LabEmployee, NoAccountId)]
    public async Task GetMyProfile_returns_the_caller_with_the_role_of_the_current_user_without_side_effects(
        string role, int employeeId)
    {
        var employee = _employees.Saved.Single(e => e.Id == employeeId);
        employee.UpdateProfile("Arta Krasniqi", employee.Email, "Biokimi");

        var profile = await Service(FakeCurrentUser.Staff(employeeId, role)).GetMyProfile();

        Assert.Equal(employeeId, profile.EmployeeId);
        Assert.Equal("Arta Krasniqi", profile.FullName);
        Assert.Equal(employee.Email, profile.Email);
        Assert.Equal(role, profile.Role);
        Assert.Equal("Biokimi", profile.Specialization);
        Assert.Empty(profile.Permissions);
        AssertNothingSaved();
        Assert.Equal(0, _accounts.StateReads);
    }

    [Fact]
    public async Task GetMyProfile_takes_the_role_and_permissions_from_the_current_user_not_from_the_employee_row()
    {
        // The current user is read from the account on every request; the stored role here is still Technician.
        var profile = await Service(
            FakeCurrentUser.Staff(TechnicianId, Roles.LabEmployee, Permissions.CanReopenAnalysis)).GetMyProfile();

        Assert.Equal(Roles.LabEmployee, profile.Role);
        Assert.Equal([Permissions.CanReopenAnalysis], profile.Permissions);
    }

    [Fact]
    public async Task GetMyProfile_of_an_employee_that_does_not_exist_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => Service(FakeCurrentUser.Staff(999, Roles.Technician)).GetMyProfile());
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task GetMyProfile_is_forbidden_for_anyone_but_staff(string who)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).GetMyProfile());
    }

    // ListActiveTechnicians

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task ListActiveTechnicians_lists_only_active_technicians_by_name_without_side_effects(string role)
    {
        _employees.Seed(50, EmployeeRole.Technician, fullName: "Zana Berisha", specialization: "Hematologji");
        _employees.Seed(51, EmployeeRole.Technician, fullName: "Besa Gashi");
        _employees.Seed(52, EmployeeRole.Technician, fullName: "Agon Inactive");
        _employees.Seed(53, EmployeeRole.Technician, fullName: "Arben Noaccount");
        _employees.Seed(54, EmployeeRole.LabEmployee, fullName: "Blerta Lab");
        _accounts.Add(50, "zana@labflow.test", "pw", Roles.Technician);
        _accounts.Add(51, "besa@labflow.test", "pw", Roles.Technician);
        _accounts.Add(52, "agon@labflow.test", "pw", Roles.Technician).IsActive = false;
        _accounts.Add(54, "blerta@labflow.test", "pw", Roles.LabEmployee);
        _employees.Saved.Single(e => e.Id == TechnicianId).UpdateProfile("Drita Hoxha", "tech@labflow.test", null);

        var list = await Service(FakeCurrentUser.Staff(AdminId, role)).ListActiveTechnicians();

        Assert.Equal(
            [
                new TechnicianItem(51, "Besa Gashi", null),
                new TechnicianItem(TechnicianId, "Drita Hoxha", null),
                new TechnicianItem(50, "Zana Berisha", "Hematologji")
            ],
            list);
        AssertNothingSaved();
    }

    [Theory]
    [InlineData(Roles.Technician)]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task ListActiveTechnicians_is_forbidden_for_others(string who)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).ListActiveTechnicians());
        Assert.Equal(0, _accounts.StateReads);
    }
}
