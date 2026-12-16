namespace LabFlow.Domain.LabProcessing.Enums;

/// <summary>Lifecycle of a sample: Collected → Received → Processing → Completed, or Cancelled before completion.</summary>
public enum SampleStatus
{
    Collected,
    Received,
    Processing,
    Completed,
    Cancelled
}
