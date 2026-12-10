using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LabFlow.Infrastructure.Shared.Identity;

public static class StaffAccountsRegistration
{
    public const int MaxFailedAccessAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Identity for staff accounts on <see cref="LabFlowDbContext"/>, the gateway, the token service and the
    /// administrator seeder. <see cref="StaffTokenOptions"/> are bound by the web host (Api.Security).
    /// </summary>
    public static IServiceCollection AddStaffAccounts(this IServiceCollection services)
    {
        services.AddIdentityCore<StaffUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 10;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = MaxFailedAccessAttempts;
                options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;
            })
            .AddEntityFrameworkStores<LabFlowDbContext>();

        services.AddScoped<IStaffAccountGateway, IdentityStaffAccountGateway>();
        services.TryAddScoped<IEmployeeRoleReader, UnknownEmployeeRoleReader>(); // M2 registers the real reader
        services.AddSingleton<IStaffTokenService, StaffTokenService>();
        services.AddScoped<StaffAdministratorSeeder>();
        return services;
    }
}
