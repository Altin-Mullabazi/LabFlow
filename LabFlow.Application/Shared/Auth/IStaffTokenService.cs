namespace LabFlow.Application.Shared.Auth;

/// <summary>An access token for a staff member and the moment it expires.</summary>
public sealed record StaffToken(string AccessToken, DateTime ExpiresAtUtc);

/// <summary>
/// Issues the staff access token (DDD 0.7, D13). The token carries only the employee id; role, active status
/// and permissions are read from the account on every request, never from the token.
/// </summary>
public interface IStaffTokenService
{
    StaffToken CreateToken(int employeeId);
}
