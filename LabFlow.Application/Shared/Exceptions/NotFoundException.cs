namespace LabFlow.Application.Shared.Exceptions;

/// <summary>The requested entity does not exist.</summary>
public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}
