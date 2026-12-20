using LabFlow.Application.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LabFlow.Infrastructure.Shared;

public static class SharedInfrastructureRegistration
{
    /// <summary>Registers the shared persistence: <see cref="LabFlowDbContext"/> on PostgreSQL and <see cref="IUnitOfWork"/>.</summary>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<LabFlowDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        return services;
    }

    /// <summary>
    /// Registers <see cref="DatabaseInitializer"/>, which creates the database and the first administrator at startup.
    /// It does nothing unless <c>Database:InitializeOnStartup</c> in <paramref name="configuration"/> is true (set by
    /// launchSettings for local runs). Needs the staff accounts (AddStaffAccounts) and logging. In the Development
    /// environment with <c>Database:SeedDemoData</c> true it also adds the demo data (<see cref="DemoDataSeeder"/>),
    /// which needs both modules' repositories.
    /// </summary>
    public static IServiceCollection AddDatabaseInitialization(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<DemoDataSeeder>();
        return services.AddHostedService(sp => new DatabaseInitializer(
            sp.GetRequiredService<IServiceScopeFactory>(), configuration, sp.GetRequiredService<ILogger<DatabaseInitializer>>(),
            sp.GetService<IHostEnvironment>()));
    }
}
