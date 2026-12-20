using LabFlow.Application.PatientPortal.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LabFlow.Infrastructure.PatientPortal.Sms;

public static class SmsRegistration
{
    public const string Simulated = "Simulated";
    public const string External = "External";

    /// <summary>
    /// <see cref="ISmsSender"/> = <see cref="QueuedSmsSender"/> around the strategy named by <c>Sms:Provider</c>
    /// (Simulated by default). The same singleton is the hosted service that sends the queued messages.
    /// </summary>
    public static IServiceCollection AddSmsSender(this IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration["Sms:Provider"];
        if (string.IsNullOrWhiteSpace(provider))
        {
            provider = Simulated;
        }

        if (provider != Simulated && provider != External)
        {
            throw new InvalidOperationException(
                $"Unknown Sms:Provider '{provider}'. Use \"{Simulated}\" or \"{External}\".");
        }

        var logMessageText = configuration.GetValue("Sms:LogMessageText", false);

        services.AddSingleton(sp =>
        {
            var loggers = sp.GetRequiredService<ILoggerFactory>();
            ISmsSender inner = provider == External
                ? new ExternalSmsSender()
                : new SimulatedSmsSender(loggers.CreateLogger<SimulatedSmsSender>(), logMessageText);
            return new QueuedSmsSender(inner, loggers.CreateLogger<QueuedSmsSender>());
        });
        services.AddSingleton<ISmsSender>(sp => sp.GetRequiredService<QueuedSmsSender>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<QueuedSmsSender>());
        return services;
    }
}
