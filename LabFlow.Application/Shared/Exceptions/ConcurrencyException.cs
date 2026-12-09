namespace LabFlow.Application.Shared.Exceptions;

/// <summary>The data was changed by someone else; reload and try again.</summary>
public class ConcurrencyException : Exception
{
    public ConcurrencyException(string message) : base(message) { }
}
