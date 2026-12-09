namespace LabFlow.Application.Shared.Exceptions;

/// <summary>The caller is not allowed to perform this operation.</summary>
public class ForbiddenException : Exception
{
    public ForbiddenException(string message) : base(message) { }
}
