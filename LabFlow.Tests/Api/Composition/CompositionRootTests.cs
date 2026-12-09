using LabFlow.Api.Composition;
using LabFlow.Application.Shared;
using LabFlow.Infrastructure.Shared;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Api.Composition;

/// <summary>The shared kernel is wired: every port resolves, without opening a database connection.</summary>
public class CompositionRootTests
{
    [Fact]
    public void Shared_ports_resolve_to_their_implementations()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LabFlow"] = "Host=localhost;Database=unused"
            })
            .Build();
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddLabFlow(configuration)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.IsType<SystemClock>(provider.GetRequiredService<IClock>());
        Assert.IsType<InProcessEventPublisher>(provider.GetRequiredService<IEventPublisher>());
        Assert.IsType<AuditLog>(scope.ServiceProvider.GetRequiredService<IAuditLog>());
        Assert.IsType<EfUnitOfWork>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }
}
