namespace LabFlow.Application.Shared.Exceptions;

/// <summary>The input is not valid.</summary>
public class ValidationException : Exception
{
    public ValidationException(string message) : base(message) { }
}
