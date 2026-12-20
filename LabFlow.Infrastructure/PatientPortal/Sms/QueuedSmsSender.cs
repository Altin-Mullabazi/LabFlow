using System.Threading.Channels;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.ValueObjects;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LabFlow.Infrastructure.PatientPortal.Sms;

/// <summary>
/// Decorator (D16): <see cref="Send"/> only queues the message and returns, so callers never wait for the provider.
/// A background loop hands the messages to the inner sender in order; a failure of one message is logged and the loop
/// goes on. When the queue is full the message is dropped with a warning. On shutdown the queue is drained for a
/// limited time. Logs never contain the number or the text.
/// </summary>
internal sealed class QueuedSmsSender : BackgroundService, ISmsSender
{
    public const int DefaultCapacity = 1000;
    public static readonly TimeSpan DefaultDrainTimeout = TimeSpan.FromSeconds(10);

    private readonly Channel<(PhoneNumber To, string Message)> _queue;
    private readonly ILogger _logger;
    private readonly TimeSpan _drainTimeout;
    private readonly CancellationTokenSource _abort = new();
    private volatile bool _stopping;

    public QueuedSmsSender(ISmsSender inner, ILogger logger)
        : this(inner, logger, DefaultCapacity, DefaultDrainTimeout)
    {
    }

    public QueuedSmsSender(ISmsSender inner, ILogger logger, int capacity, TimeSpan drainTimeout)
    {
        Inner = inner;
        _logger = logger;
        _drainTimeout = drainTimeout;
        _queue = Channel.CreateBounded<(PhoneNumber, string)>(new BoundedChannelOptions(capacity)
        {
            // With Wait, TryWrite returns false when full (Drop* modes would report success and drop silently).
            // Send never calls WriteAsync, so no caller ever waits.
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });
    }

    /// <summary>The strategy that really sends.</summary>
    public ISmsSender Inner { get; }

    public Task Send(PhoneNumber to, string message)
    {
        if (!_queue.Writer.TryWrite((to, message)))
        {
            _logger.LogWarning(_stopping
                ? "SMS queue is closed (shutting down); the message was dropped."
                : "SMS queue is full; the message was dropped.");
        }

        return Task.CompletedTask;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Not bound to stoppingToken: on shutdown the loop drains the queue until it is empty or the drain is aborted.
        try
        {
            while (await _queue.Reader.WaitToReadAsync(_abort.Token))
            {
                while (!_abort.IsCancellationRequested && _queue.Reader.TryRead(out var sms))
                {
                    try
                    {
                        await Inner.Send(sms.To, sms.Message);
                    }
                    catch (Exception e)
                    {
                        _logger.LogError("SMS provider failed ({Error}); the message was not sent.", e.GetType().Name);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (_abort.IsCancellationRequested)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _stopping = true;
        _queue.Writer.TryComplete();

        var running = ExecuteTask ?? Task.CompletedTask;
        var drained = await Task.WhenAny(running, Task.Delay(_drainTimeout, cancellationToken)) == running;
        if (!drained)
        {
            await _abort.CancelAsync();
            _logger.LogWarning("SMS queue was not drained in time; {Count} messages were not sent.", _queue.Reader.Count);
        }

        // The loop has ended or was abandoned; do not wait for a provider call that hangs.
        await base.StopAsync(drained ? cancellationToken : new CancellationToken(canceled: true));
    }

    public override void Dispose()
    {
        _abort.Dispose();
        base.Dispose();
    }
}
