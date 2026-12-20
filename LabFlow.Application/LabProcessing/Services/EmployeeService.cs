using System.Reflection;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;

namespace LabFlow.Application.LabProcessing.Services;

/// <summary>
/// Employees and their login accounts (DDD 2.4, 2.11, 0.7); every operation requires an Administrator, except
/// <see cref="GetMyProfile"/> (any staff role) and <see cref="ListActiveTechnicians"/> (LabEmployee or Administrator).
/// The account store saves its own changes at once (Identity's UserManager), on the same database connection as the
/// unit of work, so account changes run inside <see cref="IUnitOfWork.InTransaction"/> together with the employee row
/// and the audit row: either all are stored or none.
/// </summary>
public sealed class EmployeeService
{
    private static readonly string[] AdministratorRole = [Roles.Administrator];
    private static readonly string[] AllStaffRoles = [Roles.LabEmployee, Roles.Technician, Roles.Administrator];
    private static readonly string[] AssigningRoles = [Roles.LabEmployee, Roles.Administrator];

    /// <summary>The names of all permissions: the constants of <see cref="Permissions"/>.</summary>
    private static readonly IReadOnlySet<string> KnownPermissions = typeof(Permissions)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToHashSet(StringComparer.Ordinal);

    private readonly IEmployeeRepository _employees;
    private readonly IStaffAccountGateway _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public EmployeeService(
        IEmployeeRepository employees,
        IStaffAccountGateway accounts,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _employees = employees;
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <summary>
    /// Creates an employee and its login account with a generated temporary password, which is returned once and
    /// never stored in clear, audited or logged. If any step fails, neither the employee nor the account remains.
    /// </summary>
    public async Task<CreatedEmployee> CreateEmployee(
        string personalNumber, string fullName, string email, EmployeeRole role, string? specialization)
    {
        StaffRoleGuard.Require(_currentUser, AdministratorRole);

        var employee = Employee.Create(personalNumber, fullName, email, role, specialization);
        if (await _employees.FindByPersonalNumber(employee.PersonalNumber) is not null)
        {
            throw new ConflictException($"An employee with personal number '{employee.PersonalNumber}' already exists.");
        }

        if (await _employees.FindByEmail(employee.Email) is not null)
        {
            throw new ConflictException($"An employee with email '{employee.Email}' already exists.");
        }

        var password = TemporaryPassword.Generate();
        await _unitOfWork.InTransaction(async () =>
        {
            await _employees.Add(employee);
            await _unitOfWork.SaveChanges(); // assigns the id of the account and the audit row
            await _accounts.CreateAccount(employee.Id, employee.Email, password);
            _audit.Record("EmployeeCreated", nameof(Employee), employee.Id, $"Role {employee.Role}");
            await _unitOfWork.SaveChanges();
        });

        return new CreatedEmployee(employee.Id, password);
    }

    /// <summary>Updates the profile; a new email also becomes the login of the account, in the same transaction.</summary>
    public async Task UpdateEmployee(int employeeId, string fullName, string email, string? specialization)
    {
        StaffRoleGuard.Require(_currentUser, AdministratorRole);

        var employee = await RequireEmployee(employeeId);

        // Checked before the change, against the stored emails (the repository trims and lower-cases).
        if (!string.IsNullOrWhiteSpace(email) && await _employees.FindByEmail(email) is { } owner && owner.Id != employeeId)
        {
            throw new ConflictException($"An employee with email '{email.Trim().ToLowerInvariant()}' already exists.");
        }

        var previousEmail = employee.Email;
        employee.UpdateProfile(fullName, email, specialization);
        var emailChanged = employee.Email != previousEmail;

        var hasAccount = emailChanged && await _accounts.GetAccountState(employeeId) is not null;
        await _unitOfWork.InTransaction(async () =>
        {
            _audit.Record("EmployeeUpdated", nameof(Employee), employeeId);
            await _unitOfWork.SaveChanges();
            if (hasAccount)
            {
                await _accounts.ChangeEmail(employeeId, employee.Email);
            }
        });
    }

    /// <summary>
    /// Changes the role of another employee. An administrator cannot change their own role, so at least one
    /// administrator always remains.
    /// </summary>
    public async Task ChangeRole(int employeeId, EmployeeRole role)
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, AdministratorRole);

        var employee = await RequireEmployee(employeeId);
        if (employeeId == callerEmployeeId)
        {
            throw new DomainException("An administrator cannot change their own role.");
        }

        var previousRole = employee.Role;
        employee.ChangeRole(role);
        _audit.Record("EmployeeRoleChanged", nameof(Employee), employeeId, $"{previousRole} -> {employee.Role}");
        await _unitOfWork.SaveChanges();
    }

    public async Task SetPermission(int employeeId, string permission, bool granted)
    {
        StaffRoleGuard.Require(_currentUser, AdministratorRole);

        if (permission is null || !KnownPermissions.Contains(permission))
        {
            throw new ValidationException(
                $"Unknown permission '{permission}'; known permissions: {string.Join(", ", KnownPermissions)}.");
        }

        await RequireEmployee(employeeId);
        if (await _accounts.GetAccountState(employeeId) is null)
        {
            throw new NotFoundException($"Employee {employeeId} has no login account.");
        }

        await _unitOfWork.InTransaction(async () =>
        {
            await _accounts.SetPermission(employeeId, permission, granted);
            _audit.Record("EmployeePermissionSet", nameof(Employee), employeeId,
                $"{permission} {(granted ? "granted" : "revoked")}");
            await _unitOfWork.SaveChanges();
        });
    }

    /// <summary>Deactivates the account (login refused); the employee's data and processes are not changed.</summary>
    public async Task DeactivateEmployee(int employeeId)
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, AdministratorRole);

        await RequireEmployee(employeeId);
        if (employeeId == callerEmployeeId)
        {
            throw new DomainException("An administrator cannot deactivate their own account.");
        }

        await SetActive(employeeId, isActive: false, "EmployeeDeactivated");
    }

    public async Task ActivateEmployee(int employeeId)
    {
        StaffRoleGuard.Require(_currentUser, AdministratorRole);

        await RequireEmployee(employeeId);
        await SetActive(employeeId, isActive: true, "EmployeeActivated");
    }

    public async Task<EmployeeDetail> GetEmployee(int employeeId)
    {
        StaffRoleGuard.Require(_currentUser, AdministratorRole);

        var employee = await RequireEmployee(employeeId);
        return ToDetail(employee, await _accounts.GetAccountState(employeeId));
    }

    /// <summary>
    /// All employees by full name. The account state is read once per employee; the staff of a laboratory is small,
    /// so this is acceptable here.
    /// </summary>
    public async Task<IReadOnlyList<EmployeeDetail>> ListEmployees()
    {
        StaffRoleGuard.Require(_currentUser, AdministratorRole);

        var details = new List<EmployeeDetail>();
        foreach (var employee in await _employees.List())
        {
            details.Add(ToDetail(employee, await _accounts.GetAccountState(employee.Id)));
        }

        return details;
    }

    /// <summary>
    /// The profile of the caller. The role and the permissions are those of <see cref="ICurrentUser"/>, which are
    /// read from the account on every request; the token carries only the employee id. No side effects.
    /// </summary>
    public async Task<MyProfile> GetMyProfile()
    {
        var callerEmployeeId = StaffRoleGuard.Require(_currentUser, AllStaffRoles);

        var employee = await RequireEmployee(callerEmployeeId);
        var permissions = KnownPermissions
            .Where(_currentUser.HasPermission)
            .Order(StringComparer.Ordinal)
            .ToList();

        return new MyProfile(
            callerEmployeeId, employee.FullName, employee.Email, _currentUser.Role!, employee.Specialization, permissions);
    }

    /// <summary>
    /// The technicians with an active account, by full name (then id), for assigning analyses. The account state is
    /// read once per technician, as in <see cref="ListEmployees"/>. No side effects.
    /// </summary>
    public async Task<IReadOnlyList<TechnicianItem>> ListActiveTechnicians()
    {
        StaffRoleGuard.Require(_currentUser, AssigningRoles);

        var technicians = new List<TechnicianItem>();
        foreach (var employee in (await _employees.List()).Where(e => e.Role == EmployeeRole.Technician))
        {
            if (await _accounts.GetAccountState(employee.Id) is { IsActive: true })
            {
                technicians.Add(new TechnicianItem(employee.Id, employee.FullName, employee.Specialization));
            }
        }

        return technicians
            .OrderBy(t => t.FullName, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(t => t.EmployeeId)
            .ToList();
    }

    private async Task SetActive(int employeeId, bool isActive, string auditAction)
    {
        await _unitOfWork.InTransaction(async () =>
        {
            await _accounts.SetActive(employeeId, isActive);
            _audit.Record(auditAction, nameof(Employee), employeeId);
            await _unitOfWork.SaveChanges();
        });
    }

    private async Task<Employee> RequireEmployee(int employeeId) =>
        await _employees.GetById(employeeId) ?? throw new NotFoundException($"Employee {employeeId} does not exist.");

    private static EmployeeDetail ToDetail(Employee e, StaffAccountState? account) =>
        new(e.Id, e.PersonalNumber, e.FullName, e.Email, e.Role.ToString(), e.Specialization,
            account?.IsActive ?? false,
            account?.Permissions.Contains(Permissions.CanReopenAnalysis) ?? false);
}
