namespace LabFlow.Application.Shared;

/// <summary>Current time, abstracted so that it can be fixed in tests.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
