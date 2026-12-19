namespace LabFlow.Application.Shared.Auth;

public enum CredentialCheckStatus
{
    Succeeded,
    InvalidCredentials,
    LockedOut,
    Inactive
}

/// <summary>Outcome of a credential check. <see cref="EmployeeId"/> is set only when it succeeded.</summary>
public sealed record CredentialCheckResult(CredentialCheckStatus Status, int? EmployeeId = null)
{
    public static CredentialCheckResult Success(int employeeId) => new(CredentialCheckStatus.Succeeded, employeeId);
}

public enum PasswordChangeStatus
{
    Succeeded,
    AccountNotFound,
    WrongCurrentPassword,
    InvalidNewPassword
}

public sealed record PasswordChangeResult(PasswordChangeStatus Status, IReadOnlyList<string> Errors)
{
    public static PasswordChangeResult Of(PasswordChangeStatus status) => new(status, []);
}

/// <summary>
/// The state of a staff account as it is right now. Loaded on every staff request (DDD 0.7).
/// <see cref="Role"/> comes from <c>Employee.Role</c>, the only source of the role; null while unknown.
/// </summary>
public sealed record StaffAccountState(int EmployeeId, bool IsActive, string? Role, IReadOnlySet<string> Permissions);

/// <summary>
/// Port to the staff account store (credentials, active status, permissions, lockout).
/// Application cannot reference Identity or EF Core; Infrastructure implements this port.
/// </summary>
public interface IStaffAccountGateway
{
    /// <summary>
    /// Checks email and password. A wrong password counts toward the temporary lockout; an inactive account
    /// is reported only after a correct password, so the status is not revealed to someone guessing.
    /// </summary>
    Task<CredentialCheckResult> CheckCredentials(string email, string password);

    /// <summary>The current state of the account, or null if the employee has no account.</summary>
    Task<StaffAccountState?> GetAccountState(int employeeId);

    Task<PasswordChangeResult> ChangePassword(int employeeId, string currentPassword, string newPassword);

    /// <summary>Creates the login account of an existing employee. Throws <c>ConflictException</c> on a duplicate.</summary>
    Task CreateAccount(int employeeId, string email, string password);

    /// <summary>
    /// Changes the email of the account and its login name (staff log in with their email).
    /// Throws <c>ConflictException</c> if another account has that email.
    /// </summary>
    Task ChangeEmail(int employeeId, string email);

    Task SetActive(int employeeId, bool isActive);

    Task SetPermission(int employeeId, string permission, bool granted);
}
