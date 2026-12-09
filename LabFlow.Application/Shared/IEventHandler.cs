using LabFlow.Domain.Shared;

namespace LabFlow.Application.Shared;

/// <summary>Reacts to one kind of domain event.</summary>
public interface IEventHandler<in T> where T : IDomainEvent
{
    Task Handle(T e);
}
