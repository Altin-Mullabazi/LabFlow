using LabFlow.Api.Composition;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.Shared;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.PatientPortal.Events;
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

    [Fact]
    public void Patient_Portal_handlers_are_registered_and_the_match_window_comes_from_configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LabFlow"] = "Host=localhost;Database=unused",
                ["Sample:RequestMatchWindowDays"] = "5"
            })
            .Build();
        var services = new ServiceCollection().AddLogging().AddLabFlow(configuration);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.Single(services, d => d.ServiceType == typeof(RequestMatchOptions));
        Assert.Equal(5, provider.GetRequiredService<RequestMatchOptions>().WindowDays);
        Assert.Equal(
            [
                (typeof(SampleReceived), typeof(SampleReceivedHandler)),
                (typeof(AnalysisStarted), typeof(AnalysisProgressHandler)),
                (typeof(ResultValidated), typeof(AnalysisProgressHandler)),
                (typeof(ReportIssued), typeof(ReportIssuedHandler))
            ],
            provider.GetServices<EventHandlerRegistration>()
                .Where(r => r.HandlerType.Namespace == typeof(SampleReceivedHandler).Namespace)
                .Select(r => (r.EventType, r.HandlerType)));
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<AnalysisProgressHandler>());
    }

    [Fact]
    public void The_match_window_defaults_to_3_days()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:LabFlow"] = "Host=localhost;Database=unused" })
            .Build();
        using var provider = new ServiceCollection().AddLogging().AddLabFlow(configuration).BuildServiceProvider();

        Assert.Equal(3, provider.GetRequiredService<RequestMatchOptions>().WindowDays);
    }
}
