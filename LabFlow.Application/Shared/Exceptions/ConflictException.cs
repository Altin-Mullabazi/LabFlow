namespace LabFlow.Application.Shared.Exceptions;

/// <summary>The operation conflicts with existing data (unique or reference constraint).</summary>
public class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}
