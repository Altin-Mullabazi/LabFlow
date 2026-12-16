namespace LabFlow.Domain.LabProcessing.Enums;

/// <summary>Lifecycle of an analysis process: Assigned → Processing → Completed, or Cancelled before completion.</summary>
public enum ProcessStatus
{
    Assigned,
    Processing,
    Completed,
    Cancelled
}
