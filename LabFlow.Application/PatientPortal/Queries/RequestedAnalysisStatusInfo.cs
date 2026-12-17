namespace LabFlow.Application.PatientPortal.Queries;

/// <summary>The status of a requested analysis; same values as the Patient Portal domain enum.</summary>
public enum RequestedAnalysisStatusInfo
{
    Requested,
    SampleReceived,
    InProgress,
    Completed,
    Cancelled
}
