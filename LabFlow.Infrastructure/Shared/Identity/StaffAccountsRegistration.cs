using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LabFlow.Infrastructure.Shared.Identity;

public static class StaffAccountsRegistration
{
    public const int MaxFailedAccessAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Identity for staff accounts on <see cref="LabFlowDbContext"/>, the gateway, the token service and the
    /// administrator seeder (Admin:Email, Admin:Password from <paramref name="configuration"/>).
    /// <see cref="StaffTokenOptions"/> are bound by the web host (Api.Security).
    /// </summary>
    public static IServiceCollection AddStaffAccounts(this IServiceCollection services, IConfiguration configuration)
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
        services.AddScoped(sp => new StaffAdministratorSeeder(sp.GetRequiredService<IStaffAccountGateway>(), configuration));
        return services;
    }
}
