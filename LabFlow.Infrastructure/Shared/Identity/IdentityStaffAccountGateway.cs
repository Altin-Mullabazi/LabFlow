using System.Security.Claims;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LabFlow.Infrastructure.Shared.Identity;

/// <summary>
/// <see cref="IStaffAccountGateway"/> on ASP.NET Core Identity. Credentials, lockout, active flag and permissions
/// come from Identity; the role comes from <see cref="IEmployeeRoleReader"/> (Employee.Role).
/// Each write is its own operation: <see cref="UserManager{TUser}"/> saves immediately, so do not combine these
/// calls with other pending changes of the same unit of work.
/// </summary>
public sealed class IdentityStaffAccountGateway : IStaffAccountGateway
{
    public const string PermissionClaimType = "labflow:permission";

    private readonly UserManager<StaffUser> _users;
    private readonly IEmployeeRoleReader _roles;

    public IdentityStaffAccountGateway(UserManager<StaffUser> users, IEmployeeRoleReader roles)
    {
        _users = users;
        _roles = roles;
    }

    public async Task<CredentialCheckResult> CheckCredentials(string email, string password)
    {
        var user = await _users.FindByEmailAsync(email);
        if (user is null)
        {
            return new CredentialCheckResult(CredentialCheckStatus.InvalidCredentials);
        }

        if (await _users.IsLockedOutAsync(user))
        {
            return new CredentialCheckResult(CredentialCheckStatus.LockedOut);
        }

        if (!await _users.CheckPasswordAsync(user, password))
        {
            await _users.AccessFailedAsync(user);
            return new CredentialCheckResult(await _users.IsLockedOutAsync(user)
                ? CredentialCheckStatus.LockedOut
                : CredentialCheckStatus.InvalidCredentials);
        }

        await _users.ResetAccessFailedCountAsync(user);

        return user.IsActive
            ? CredentialCheckResult.Success(user.EmployeeId)
            : new CredentialCheckResult(CredentialCheckStatus.Inactive);
    }

    public async Task<StaffAccountState?> GetAccountState(int employeeId)
    {
        var user = await FindByEmployeeId(employeeId);
        if (user is null)
        {
            return null;
        }

        var permissions = (await _users.GetClaimsAsync(user))
            .Where(c => c.Type == PermissionClaimType)
            .Select(c => c.Value)
            .ToHashSet(StringComparer.Ordinal);

        var role = await _roles.GetRole(employeeId);
        return new StaffAccountState(employeeId, user.IsActive, role, permissions);
    }

    public async Task<PasswordChangeResult> ChangePassword(int employeeId, string currentPassword, string newPassword)
    {
        var user = await FindByEmployeeId(employeeId);
        if (user is null)
        {
            return PasswordChangeResult.Of(PasswordChangeStatus.AccountNotFound);
        }

        var result = await _users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (result.Succeeded)
        {
            return PasswordChangeResult.Of(PasswordChangeStatus.Succeeded);
        }

        return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
            ? PasswordChangeResult.Of(PasswordChangeStatus.WrongCurrentPassword)
            : new PasswordChangeResult(PasswordChangeStatus.InvalidNewPassword, result.Errors.Select(e => e.Description).ToList());
    }

    public async Task CreateAccount(int employeeId, string email, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrEmpty(password);

        if (await FindByEmployeeId(employeeId) is not null)
        {
            throw new ConflictException($"Employee {employeeId} already has a login account.");
        }

        var user = new StaffUser { EmployeeId = employeeId, UserName = email, Email = email, IsActive = true };

        IdentityResult result;
        try
        {
            result = await _users.CreateAsync(user, password);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            throw new ConflictException("A login account with the same employee or email already exists.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23503" })
        {
            throw new ConflictException($"Employee {employeeId} does not exist.");
        }

        if (result.Succeeded)
        {
            return;
        }

        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            throw new ConflictException($"A login account with email '{email}' already exists.");
        }

        throw new ValidationException("The account is not valid: " + string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    public async Task ChangeEmail(int employeeId, string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        var user = await RequireByEmployeeId(employeeId);
        var owner = await _users.FindByEmailAsync(email);
        if (owner is not null && owner.Id != user.Id)
        {
            throw new ConflictException($"A login account with email '{email}' already exists.");
        }

        // One update: UpdateAsync validates both and refreshes the normalized user name and email.
        user.UserName = email;
        user.Email = email;

        IdentityResult result;
        try
        {
            result = await _users.UpdateAsync(user);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            throw new ConflictException($"A login account with email '{email}' already exists.");
        }

        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            throw new ConflictException($"A login account with email '{email}' already exists.");
        }

        await Ensure(result);
    }

    public async Task SetActive(int employeeId, bool isActive)
    {
        var user = await RequireByEmployeeId(employeeId);
        user.IsActive = isActive;
        await Ensure(await _users.UpdateAsync(user));
    }

    public async Task SetPermission(int employeeId, string permission, bool granted)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        var user = await RequireByEmployeeId(employeeId);
        var existing = (await _users.GetClaimsAsync(user))
            .Where(c => c.Type == PermissionClaimType && c.Value == permission)
            .ToList();

        if (granted && existing.Count == 0)
        {
            await Ensure(await _users.AddClaimAsync(user, new Claim(PermissionClaimType, permission)));
        }
        else if (!granted && existing.Count > 0)
        {
            await Ensure(await _users.RemoveClaimsAsync(user, existing));
        }
    }

    private Task<StaffUser?> FindByEmployeeId(int employeeId) =>
        _users.Users.SingleOrDefaultAsync(u => u.EmployeeId == employeeId);

    private async Task<StaffUser> RequireByEmployeeId(int employeeId) =>
        await FindByEmployeeId(employeeId) ?? throw new NotFoundException($"Employee {employeeId} has no login account.");

    private static Task Ensure(IdentityResult result) =>
        result.Succeeded
            ? Task.CompletedTask
            : throw new ValidationException(string.Join(" ", result.Errors.Select(e => e.Description)));
}
