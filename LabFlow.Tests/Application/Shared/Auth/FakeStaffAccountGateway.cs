using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;

namespace LabFlow.Tests.Application.Shared.Auth;

/// <summary>In-memory stand-in for the Identity gateway: no database, no hashing, no lockout.</summary>
public sealed class FakeStaffAccountGateway : IStaffAccountGateway
{
    public sealed class Account
    {
        public required int EmployeeId { get; init; }
        public required string Email { get; set; }
        public required string Password { get; set; }
        public bool IsActive { get; set; } = true;
        public bool LockedOut { get; set; }
        public string? Role { get; set; }
        public HashSet<string> Permissions { get; } = new();
    }

    public List<Account> Accounts { get; } = new();

    public int StateReads { get; private set; }

    public Account Add(int employeeId, string email, string password, string? role = null)
    {
        var account = new Account { EmployeeId = employeeId, Email = email, Password = password, Role = role };
        Accounts.Add(account);
        return account;
    }

    public Account Get(int employeeId) => Accounts.Single(a => a.EmployeeId == employeeId);

    public Task<CredentialCheckResult> CheckCredentials(string email, string password)
    {
        var a = Accounts.SingleOrDefault(x => string.Equals(x.Email, email, StringComparison.OrdinalIgnoreCase));
        CredentialCheckResult result =
            a is null ? new(CredentialCheckStatus.InvalidCredentials)
            : a.LockedOut ? new(CredentialCheckStatus.LockedOut)
            : a.Password != password ? new(CredentialCheckStatus.InvalidCredentials)
            : !a.IsActive ? new(CredentialCheckStatus.Inactive)
            : CredentialCheckResult.Success(a.EmployeeId);
        return Task.FromResult(result);
    }

    public Task<StaffAccountState?> GetAccountState(int employeeId)
    {
        StateReads++;
        var a = Accounts.SingleOrDefault(x => x.EmployeeId == employeeId);
        return Task.FromResult(a is null ? null : new StaffAccountState(a.EmployeeId, a.IsActive, a.Role, a.Permissions.ToHashSet()));
    }

    public Task<PasswordChangeResult> ChangePassword(int employeeId, string currentPassword, string newPassword)
    {
        var a = Accounts.SingleOrDefault(x => x.EmployeeId == employeeId);
        if (a is null) return Task.FromResult(PasswordChangeResult.Of(PasswordChangeStatus.AccountNotFound));
        if (a.Password != currentPassword) return Task.FromResult(PasswordChangeResult.Of(PasswordChangeStatus.WrongCurrentPassword));
        if (newPassword.Length < 8) return Task.FromResult(new PasswordChangeResult(PasswordChangeStatus.InvalidNewPassword, ["Too short."]));
        a.Password = newPassword;
        return Task.FromResult(PasswordChangeResult.Of(PasswordChangeStatus.Succeeded));
    }

    public Task CreateAccount(int employeeId, string email, string password)
    {
        Add(employeeId, email, password);
        return Task.CompletedTask;
    }

    /// <summary>The (employeeId, email) of every <see cref="ChangeEmail"/> call.</summary>
    public List<(int EmployeeId, string Email)> EmailChanges { get; } = new();

    public Task ChangeEmail(int employeeId, string email)
    {
        if (Accounts.Any(a => a.EmployeeId != employeeId && string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConflictException($"A login account with email '{email}' already exists.");
        }

        Get(employeeId).Email = email;
        EmailChanges.Add((employeeId, email));
        return Task.CompletedTask;
    }

    public Task SetActive(int employeeId, bool isActive)
    {
        Get(employeeId).IsActive = isActive;
        return Task.CompletedTask;
    }

    public Task SetPermission(int employeeId, string permission, bool granted)
    {
        if (granted) Get(employeeId).Permissions.Add(permission);
        else Get(employeeId).Permissions.Remove(permission);
        return Task.CompletedTask;
    }
}

public sealed class FakeStaffTokenService : IStaffTokenService
{
    public StaffToken CreateToken(int employeeId) => new($"token-{employeeId}", DateTime.UnixEpoch);
}
