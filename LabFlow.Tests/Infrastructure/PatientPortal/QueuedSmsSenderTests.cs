using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Tests.Application.PatientPortal;
using Microsoft.Extensions.Logging;
using Xunit;
using static LabFlow.Tests.Infrastructure.PatientPortal.SmsTestSupport;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

public class QueuedSmsSenderTests
{
    private static readonly PhoneNumber Phone = PhoneNumber.Parse("+38344123456", "+383");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly FakeSmsSender _inner = new();
    private readonly CapturingLogger _logger = new();

    /// <summary>Completes when the inner sender has recorded <paramref name="count"/> messages.</summary>
    private async Task WaitForSent(int count)
    {
        using var cts = new CancellationTokenSource(Timeout);
        while (_inner.Sent.Count < count)
        {
            await Task.Delay(5, cts.Token);
        }
    }

    [Fact]
    public async Task Send_returns_before_the_inner_sender_finishes()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _inner.OnSend = (_, _) => { started.TrySetResult(); return release.Task; };
        var (sender, service) = Queued(_inner, _logger);
        await service.StartAsync(CancellationToken.None);

        var send = sender.Send(Phone, "Your code is 123456");

        Assert.True(send.IsCompletedSuccessfully);
        await started.Task.WaitAsync(Timeout);
        Assert.Empty(_inner.Sent); // the provider is still busy
        release.SetResult();
        await WaitForSent(1);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Messages_arrive_in_order()
    {
        var (sender, service) = Queued(_inner, _logger);
        await service.StartAsync(CancellationToken.None);

        for (var i = 0; i < 50; i++)
        {
            await sender.Send(Phone, $"m{i}");
        }

        await WaitForSent(50);
        Assert.Equal(Enumerable.Range(0, 50).Select(i => $"m{i}"), _inner.Sent.Select(s => s.Message));
        Assert.All(_inner.Sent, s => Assert.Equal(Phone, s.To));
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_failing_message_is_logged_without_number_or_text_and_later_messages_are_sent()
    {
        _inner.OnSend = (_, m) => m == "fail 999111" ? throw new TimeoutException("provider down") : Task.CompletedTask;
        var (sender, service) = Queued(_inner, _logger);
        await service.StartAsync(CancellationToken.None);

        await sender.Send(Phone, "fail 999111");
        await sender.Send(Phone, "ok");

        await WaitForSent(1);
        Assert.Equal(["ok"], _inner.Sent.Select(s => s.Message));
        var error = Assert.Single(_logger.Lines, l => l.Level == LogLevel.Error);
        Assert.Contains("provider failed", error.Text);
        Assert.DoesNotContain("999111", error.Text);
        Assert.DoesNotContain("123456", error.Text);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_full_queue_drops_the_message_with_a_warning_and_does_not_throw()
    {
        var (sender, _) = Queued(_inner, _logger, capacity: 2); // not started: nothing is read

        for (var i = 0; i < 5; i++)
        {
            await sender.Send(Phone, $"m{i}");
        }

        var warnings = _logger.Lines.Where(l => l.Level == LogLevel.Warning).ToList();
        Assert.Equal(3, warnings.Count);
        Assert.All(warnings, w => Assert.Contains("full", w.Text));
        Assert.All(warnings, w => Assert.DoesNotContain("44123456", w.Text));
    }

    [Fact]
    public async Task StopAsync_drains_the_pending_messages()
    {
        var release = new TaskCompletionSource();
        _inner.OnSend = (_, _) => release.Task;
        var (sender, service) = Queued(_inner, _logger);
        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 10; i++)
        {
            await sender.Send(Phone, $"m{i}");
        }

        var stop = service.StopAsync(CancellationToken.None);
        release.SetResult();
        await stop.WaitAsync(Timeout);

        Assert.Equal(10, _inner.Sent.Count);
        Assert.DoesNotContain(_logger.Lines, l => l.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task StopAsync_gives_up_after_the_drain_timeout_and_logs_only_the_count_left()
    {
        var busy = new TaskCompletionSource();
        _inner.OnSend = (_, _) => { busy.TrySetResult(); return new TaskCompletionSource().Task; }; // the provider hangs
        var (sender, service) = Queued(_inner, _logger, drainTimeout: TimeSpan.FromMilliseconds(50));
        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 4; i++)
        {
            await sender.Send(Phone, $"m{i}");
        }

        await busy.Task.WaitAsync(Timeout); // the first message is in the provider before the shutdown starts

        await service.StopAsync(CancellationToken.None).WaitAsync(Timeout);

        var warning = Assert.Single(_logger.Lines, l => l.Level == LogLevel.Warning);
        Assert.Contains("3 messages", warning.Text); // one is stuck in the provider, three are still queued
    }

    [Fact]
    public async Task Send_after_stop_does_not_throw()
    {
        var (sender, service) = Queued(_inner, _logger);
        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);

        await sender.Send(Phone, "late");

        Assert.Empty(_inner.Sent);
        Assert.Contains(_logger.Lines, l => l.Level == LogLevel.Warning && l.Text.Contains("closed"));
    }
}
