using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.Shared;
using LabFlow.Infrastructure.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace LabFlow.Tests.Infrastructure.Shared;

/// <summary>Publishing and handler retry (DDD 0.5.2, tests b–e).</summary>
public class InProcessEventPublisherTests
{
    [Fact]
    public async Task Handlers_of_the_event_run_and_handlers_of_other_events_do_not()
    {
        var (publisher, calls, _) = Build(s => s
            .AddEventHandler<SomethingHappened, FirstHandler>()
            .AddEventHandler<SomethingHappened, SecondHandler>()
            .AddEventHandler<SomethingElseHappened, OtherEventHandler>());

        await publisher.Publish(new SomethingHappened(DateTime.UtcNow));

        Assert.Equal([nameof(FirstHandler), nameof(SecondHandler)], calls.Handlers);
    }

    [Fact]
    public async Task A_handler_that_conflicts_twice_succeeds_on_the_third_attempt()
    {
        var (publisher, calls, logger) = Build(s => s.AddEventHandler<SomethingHappened, FirstHandler>());
        calls.FailNext(nameof(FirstHandler), new ConcurrencyException("c1"), new ConcurrencyException("c2"));

        await publisher.Publish(new SomethingHappened(DateTime.UtcNow));

        Assert.Equal(3, calls.Attempts(nameof(FirstHandler)));
        Assert.Equal(1, calls.Successes(nameof(FirstHandler)));
        Assert.Empty(logger.Errors);
    }

    [Fact]
    public async Task A_handler_that_always_conflicts_stops_after_three_attempts_is_logged_and_others_still_run()
    {
        var (publisher, calls, logger) = Build(s => s
            .AddEventHandler<SomethingHappened, FirstHandler>()
            .AddEventHandler<SomethingHappened, SecondHandler>());
        calls.FailNext(nameof(FirstHandler),
            new ConcurrencyException("c1"), new ConcurrencyException("c2"), new ConcurrencyException("c3"));

        await publisher.Publish(new SomethingHappened(DateTime.UtcNow)); // does not throw

        Assert.Equal(InProcessEventPublisher.MaxAttempts, calls.Attempts(nameof(FirstHandler)));
        Assert.Equal(0, calls.Successes(nameof(FirstHandler)));
        Assert.Equal(1, calls.Successes(nameof(SecondHandler)));
        var error = Assert.Single(logger.Errors);
        Assert.IsType<ConcurrencyException>(error);
    }

    [Fact]
    public async Task Any_other_exception_is_not_retried_is_logged_and_others_still_run()
    {
        var (publisher, calls, logger) = Build(s => s
            .AddEventHandler<SomethingHappened, FirstHandler>()
            .AddEventHandler<SomethingHappened, SecondHandler>());
        calls.FailNext(nameof(FirstHandler), new InvalidOperationException("boom"));

        await publisher.Publish(new SomethingHappened(DateTime.UtcNow));

        Assert.Equal(1, calls.Attempts(nameof(FirstHandler)));
        Assert.Equal(1, calls.Successes(nameof(SecondHandler)));
        Assert.IsType<InvalidOperationException>(Assert.Single(logger.Errors));
    }

    [Fact]
    public async Task Every_attempt_gets_a_new_scope()
    {
        var (publisher, calls, _) = Build(s => s.AddEventHandler<SomethingHappened, FirstHandler>());
        calls.FailNext(nameof(FirstHandler), new ConcurrencyException("c1"), new ConcurrencyException("c2"));

        await publisher.Publish(new SomethingHappened(DateTime.UtcNow));

        Assert.Equal(3, calls.ScopeIds.Distinct().Count());
        Assert.Equal(3, calls.DisposedScopes);
    }

    private static (IEventPublisher Publisher, Calls Calls, CapturingLogger Logger) Build(
        Func<IServiceCollection, IServiceCollection> register)
    {
        var calls = new Calls();
        var logger = new CapturingLogger();
        var services = new ServiceCollection()
            .AddSingleton(calls)
            .AddSingleton<ILogger<InProcessEventPublisher>>(logger)
            .AddScoped<ScopeMarker>()
            .AddSingleton<IEventPublisher, InProcessEventPublisher>();
        register(services);
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        return (provider.GetRequiredService<IEventPublisher>(), calls, logger);
    }

    private sealed record SomethingHappened(DateTime OccurredAt) : IDomainEvent;

    private sealed record SomethingElseHappened(DateTime OccurredAt) : IDomainEvent;

    /// <summary>A scoped dependency, standing in for the DbContext / unit of work of one attempt.</summary>
    private sealed class ScopeMarker : IDisposable
    {
        private readonly Calls _calls;

        public ScopeMarker(Calls calls)
        {
            _calls = calls;
        }

        public Guid Id { get; } = Guid.NewGuid();

        public void Dispose() => _calls.DisposedScopes++;
    }

    private abstract class RecordingHandler<T>(Calls calls, ScopeMarker scope) : IEventHandler<T> where T : IDomainEvent
    {
        public Task Handle(T e)
        {
            calls.Record(GetType().Name, scope.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class FirstHandler(Calls calls, ScopeMarker scope) : RecordingHandler<SomethingHappened>(calls, scope);

    private sealed class SecondHandler(Calls calls, ScopeMarker scope) : RecordingHandler<SomethingHappened>(calls, scope);

    private sealed class OtherEventHandler(Calls calls, ScopeMarker scope) : RecordingHandler<SomethingElseHappened>(calls, scope);

    private sealed class Calls
    {
        private readonly Dictionary<string, Queue<Exception>> _failures = new();
        private readonly List<(string Handler, bool Succeeded)> _attempts = new();

        public List<Guid> ScopeIds { get; } = new();

        public int DisposedScopes { get; set; }

        public IEnumerable<string> Handlers => _attempts.Where(a => a.Succeeded).Select(a => a.Handler);

        public void FailNext(string handler, params Exception[] exceptions) =>
            _failures[handler] = new Queue<Exception>(exceptions);

        public void Record(string handler, Guid scopeId)
        {
            ScopeIds.Add(scopeId);
            if (_failures.TryGetValue(handler, out var queue) && queue.TryDequeue(out var exception))
            {
                _attempts.Add((handler, false));
                throw exception;
            }

            _attempts.Add((handler, true));
        }

        public int Attempts(string handler) => _attempts.Count(a => a.Handler == handler);

        public int Successes(string handler) => _attempts.Count(a => a.Handler == handler && a.Succeeded);
    }

    private sealed class CapturingLogger : ILogger<InProcessEventPublisher>
    {
        public List<Exception?> Errors { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errors.Add(exception);
            }
        }
    }
}
