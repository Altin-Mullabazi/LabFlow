namespace LabFlow.Domain.Shared;

/// <summary>
/// Base class for aggregate roots. <see cref="Version"/> is the optimistic concurrency token:
/// it starts at 0 and is incremented by the persistence layer once per save in which the root,
/// any of its children, or a <see cref="Touch"/> request changed it. The domain never changes it.
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _domainEvents = new();

    public int Id { get; protected set; }

    /// <summary>Set by the persistence layer (EF Core writes it through the property).</summary>
    public int Version { get; private set; }

    /// <summary>True when the aggregate asked for a version bump without changing data. Not persisted.</summary>
    public bool TouchRequested { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void AddEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    public void ClearEvents() => _domainEvents.Clear();

    /// <summary>
    /// Requests that the next save increments <see cref="Version"/> even if no data changed,
    /// so that a concurrent writer of the same aggregate gets a conflict.
    /// </summary>
    public void Touch() => TouchRequested = true;

    /// <summary>Called by the persistence layer after a successful save; clears the touch request.</summary>
    public void AcknowledgeSaved() => TouchRequested = false;
}
