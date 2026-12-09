using LabFlow.Domain.Shared;

namespace LabFlow.Application.Shared;

/// <summary>Publishes domain events to their in-process handlers (Observer).</summary>
public interface IEventPublisher
{
    Task Publish(IDomainEvent e);
}
