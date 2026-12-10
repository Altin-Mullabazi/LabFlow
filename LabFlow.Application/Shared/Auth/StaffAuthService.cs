using LabFlow.Application.Shared.Exceptions;

namespace LabFlow.Application.Shared.Auth;

public enum StaffLoginFailure
{
    InvalidCredentials,
    LockedOut,
    Inactive
}

/// <summary>Outcome of a staff login: a token, or the reason it failed (the caller answers 401).</summary>
public sealed record StaffLoginResult(StaffToken? Token, StaffLoginFailure? Failure)
{
    public bool Succeeded => Token is not null;
}

/// <summary>Staff login and password change (DDD 0.7). Knows nothing about Identity, EF Core or JWT.</summary>
public sealed class StaffAuthService
{
    private readonly IStaffAccountGateway _accounts;
    private readonly IStaffTokenService _tokens;

    public StaffAuthService(IStaffAccountGateway accounts, IStaffTokenService tokens)
    {
        _accounts = accounts;
        _tokens = tokens;
    }

    public async Task<StaffLoginResult> Login(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            throw new ValidationException("Email and password are required.");
        }

        var check = await _accounts.CheckCredentials(email.Trim(), password);
        return check.Status switch
        {
            CredentialCheckStatus.Succeeded when check.EmployeeId is int id => new StaffLoginResult(_tokens.CreateToken(id), null),
            CredentialCheckStatus.LockedOut => new StaffLoginResult(null, StaffLoginFailure.LockedOut),
            CredentialCheckStatus.Inactive => new StaffLoginResult(null, StaffLoginFailure.Inactive),
            _ => new StaffLoginResult(null, StaffLoginFailure.InvalidCredentials)
        };
    }

    public async Task ChangePassword(int employeeId, string currentPassword, string newPassword)
    {
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
        {
            throw new ValidationException("The current and the new password are required.");
        }

        if (currentPassword == newPassword)
        {
            throw new ValidationException("The new password must differ from the current one.");
        }

        var result = await _accounts.ChangePassword(employeeId, currentPassword, newPassword);
        switch (result.Status)
        {
            case PasswordChangeStatus.Succeeded:
                return;
            case PasswordChangeStatus.AccountNotFound:
                throw new NotFoundException($"Employee {employeeId} has no login account.");
            case PasswordChangeStatus.WrongCurrentPassword:
                throw new ValidationException("The current password is not correct.");
            default:
                throw new ValidationException("The new password is not valid: " + string.Join(" ", result.Errors));
        }
    }
}
