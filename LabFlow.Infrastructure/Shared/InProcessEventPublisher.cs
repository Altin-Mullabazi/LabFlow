using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// Subject of the Observer (DDD 0.5.2, 5.1). Called by a service after <see cref="IUnitOfWork.SaveChanges"/> has
/// committed. Runs the registered handlers of the event one by one; each attempt of each handler gets a new DI scope,
/// so a new <see cref="LabFlowDbContext"/> and <see cref="IUnitOfWork"/>. A handler is retried up to
/// <see cref="MaxAttempts"/> times, only on <see cref="ConcurrencyException"/>. A failing handler is logged and
/// does not stop the others, nor fail the caller, whose change is already saved.
/// </summary>
public sealed class InProcessEventPublisher : IEventPublisher
{
    public const int MaxAttempts = 3;

    private readonly IReadOnlyList<EventHandlerRegistration> _registrations;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<InProcessEventPublisher> _logger;

    public InProcessEventPublisher(
        IEnumerable<EventHandlerRegistration> registrations,
        IServiceScopeFactory scopes,
        ILogger<InProcessEventPublisher> logger)
    {
        _registrations = registrations.ToList();
        _scopes = scopes;
        _logger = logger;
    }

    public async Task Publish(IDomainEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        foreach (var registration in _registrations.Where(r => r.EventType.IsInstanceOfType(e)))
        {
            await RunWithRetry(registration, e);
        }
    }

    private async Task RunWithRetry(EventHandlerRegistration registration, IDomainEvent e)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await using var scope = _scopes.CreateAsyncScope();
            try
            {
                var handler = scope.ServiceProvider.GetRequiredService(registration.HandlerType);
                await registration.Invoke(handler, e);
                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                // Nothing was saved; the scope is discarded and the next attempt starts from fresh state.
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt + Random.Shared.Next(0, 26)));
            }
            catch (ConcurrencyException ex)
            {
                _logger.LogError(ex,
                    "Handler {Handler} failed for event {Event} occurred at {OccurredAt} after {Attempts} attempts (concurrency conflict).",
                    registration.HandlerType.Name, e.GetType().Name, e.OccurredAt, MaxAttempts);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Handler {Handler} failed for event {Event} occurred at {OccurredAt}; not retried.",
                    registration.HandlerType.Name, e.GetType().Name, e.OccurredAt);
                return;
            }
        }
    }
}

/// <summary>
/// One handler type registered for one event type. The publisher keeps types, not instances: an instance
/// is resolved from a new scope for every attempt. Created with
/// <see cref="EventHandlerServiceCollectionExtensions.AddEventHandler{TEvent, THandler}"/>.
/// </summary>
public sealed class EventHandlerRegistration
{
    internal EventHandlerRegistration(Type eventType, Type handlerType, Func<object, IDomainEvent, Task> invoke)
    {
        EventType = eventType;
        HandlerType = handlerType;
        Invoke = invoke;
    }

    public Type EventType { get; }

    public Type HandlerType { get; }

    internal Func<object, IDomainEvent, Task> Invoke { get; }
}

public static class EventHandlerServiceCollectionExtensions
{
    /// <summary>Registers <typeparamref name="THandler"/> (scoped) as an observer of <typeparamref name="TEvent"/>. Called from Api.Composition.</summary>
    public static IServiceCollection AddEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IDomainEvent
        where THandler : class, IEventHandler<TEvent>
    {
        services.AddScoped<THandler>();
        services.AddSingleton(new EventHandlerRegistration(
            typeof(TEvent),
            typeof(THandler),
            (handler, e) => ((THandler)handler).Handle((TEvent)e)));
        return services;
    }
}
