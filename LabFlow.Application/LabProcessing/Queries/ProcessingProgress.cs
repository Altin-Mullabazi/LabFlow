namespace LabFlow.Application.LabProcessing.Queries;

/// <summary>Where the processing of a requested analysis stands, from its newest process that is not cancelled.</summary>
public enum ProcessingProgress
{
    NoProcess,
    Assigned,
    Processing,
    ResultEntered,
    ResultValidated,
    ResultRejected
}
