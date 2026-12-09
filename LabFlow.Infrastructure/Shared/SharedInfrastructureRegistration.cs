using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Infrastructure.Shared;

public static class SharedInfrastructureRegistration
{
    /// <summary>Registers the shared persistence: <see cref="LabFlowDbContext"/> on PostgreSQL.</summary>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<LabFlowDbContext>(options => options.UseNpgsql(connectionString));
        return services;
    }
}
