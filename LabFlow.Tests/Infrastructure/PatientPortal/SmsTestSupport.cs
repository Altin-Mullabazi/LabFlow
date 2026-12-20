using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Infrastructure.PatientPortal.Sms;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

/// <summary>The SMS senders are internal: tests create them through reflection and use them by their public types.</summary>
internal static class SmsTestSupport
{
    public static T Create<T>(string typeName, params object[] args) =>
        (T)Activator.CreateInstance(
            typeof(SmsRegistration).Assembly.GetType($"LabFlow.Infrastructure.PatientPortal.Sms.{typeName}", throwOnError: true)!,
            args)!;

    public static (ISmsSender Sender, BackgroundService Service) Queued(
        ISmsSender inner, ILogger logger, int capacity = 1000, TimeSpan? drainTimeout = null)
    {
        var queued = Create<object>("QueuedSmsSender", inner, logger, capacity, drainTimeout ?? TimeSpan.FromSeconds(5));
        return ((ISmsSender)queued, (BackgroundService)queued);
    }

    public static ISmsSender InnerOf(object queued) =>
        (ISmsSender)queued.GetType().GetProperty("Inner")!.GetValue(queued)!;
}

/// <summary>An ILogger that keeps the formatted lines.</summary>
internal sealed class CapturingLogger : ILogger
{
    private readonly List<(LogLevel Level, string Text)> _lines = [];

    public IReadOnlyList<(LogLevel Level, string Text)> Lines
    {
        get { lock (_lines) return _lines.ToList(); }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        lock (_lines) _lines.Add((logLevel, formatter(state, exception)));
    }
}
