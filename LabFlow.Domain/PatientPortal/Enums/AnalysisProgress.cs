namespace LabFlow.Domain.PatientPortal.Enums;

/// <summary>How far Lab Processing has got with one requested analysis, as reported to the Patient Portal.</summary>
public enum AnalysisProgress
{
    NoProcess,
    Assigned,
    Processing,
    ResultEntered,
    ResultValidated,
    ResultRejected
}
