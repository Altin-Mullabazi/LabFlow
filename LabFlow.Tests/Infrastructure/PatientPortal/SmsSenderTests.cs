using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Infrastructure.PatientPortal.Sms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using static LabFlow.Tests.Infrastructure.PatientPortal.SmsTestSupport;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

public class SmsSenderTests
{
    private static readonly PhoneNumber Phone = PhoneNumber.Parse("+38344123456", "+383");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SimulatedSmsSender_logs_one_line_with_the_masked_number_and_the_text_only_when_enabled(bool logText)
    {
        var logger = new CapturingLogger();
        var sender = Create<ISmsSender>("SimulatedSmsSender", logger, logText);

        await sender.Send(Phone, "Your code is 482913");

        var line = Assert.Single(logger.Lines).Text;
        Assert.Contains("+383******56", line);
        Assert.Contains("19 characters", line);
        Assert.DoesNotContain("44123456", line);
        Assert.Equal(logText, line.Contains("482913"));
    }

    [Fact]
    public async Task ExternalSmsSender_throws_NotSupportedException()
    {
        var sender = Create<ISmsSender>("ExternalSmsSender");

        var e = await Assert.ThrowsAsync<NotSupportedException>(() => sender.Send(Phone, "x"));
        Assert.Contains("No SMS provider is configured.", e.Message);
    }

    private static ServiceProvider Build(string? provider)
    {
        var settings = new Dictionary<string, string?>();
        if (provider is not null) settings["Sms:Provider"] = provider;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSmsSender(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("Simulated", "SimulatedSmsSender")]
    [InlineData("External", "ExternalSmsSender")]
    [InlineData(null, "SimulatedSmsSender")]
    [InlineData("", "SimulatedSmsSender")]
    public void The_provider_setting_picks_the_strategy_behind_one_queued_singleton(string? provider, string strategy)
    {
        using var sp = Build(provider);

        var sender = sp.GetRequiredService<ISmsSender>();

        Assert.Equal("QueuedSmsSender", sender.GetType().Name);
        Assert.Equal(strategy, InnerOf(sender).GetType().Name);
        Assert.Same(sender, Assert.Single(sp.GetServices<IHostedService>()));
    }

    [Fact]
    public void An_unknown_provider_fails_at_startup()
    {
        var e = Assert.Throws<InvalidOperationException>(() => Build("Twilio"));
        Assert.Contains("Twilio", e.Message);
    }
}
