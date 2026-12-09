using LabFlow.Application.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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
}
