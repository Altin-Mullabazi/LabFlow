namespace LabFlow.Domain.Shared;

/// <summary>A fact that happened in the domain. Published after the aggregate is saved.</summary>
public interface IDomainEvent
{
    DateTime OccurredAt { get; }
}
