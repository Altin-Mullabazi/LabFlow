namespace LabFlow.Domain.Shared;

/// <summary>Thrown when a business rule (invariant) of an aggregate is violated.</summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}
