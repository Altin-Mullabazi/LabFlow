using LabFlow.Application.Shared.Auth;
using Microsoft.Extensions.Configuration;

namespace LabFlow.Infrastructure.Shared.Identity;

/// <summary>
/// Creates the login account of the first administrator from configuration (<c>Admin:Email</c>,
/// <c>Admin:Password</c>, from user-secrets). Idempotent.
/// TODO (M2): the account needs an employee whose Employee.Role is Administrator (the only source of the role).
/// Once Employee exists, startup creates that employee first and then calls <see cref="Seed"/> with its id.
/// Until then nothing calls this seeder at startup.
/// </summary>
public sealed class StaffAdministratorSeeder
{
    private readonly IStaffAccountGateway _accounts;
    private readonly IConfiguration _configuration;

    public StaffAdministratorSeeder(IStaffAccountGateway accounts, IConfiguration configuration)
    {
        _accounts = accounts;
        _configuration = configuration;
    }

    /// <returns>True if the account was created; false if it already exists or Admin:Email/Admin:Password are not set.</returns>
    public async Task<bool> Seed(int administratorEmployeeId)
    {
        var email = _configuration["Admin:Email"];
        var password = _configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            return false;
        }

        if (await _accounts.GetAccountState(administratorEmployeeId) is not null)
        {
            return false;
        }

        await _accounts.CreateAccount(administratorEmployeeId, email, password);
        return true;
    }
}
