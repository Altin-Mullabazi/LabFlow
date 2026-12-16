using LabFlow.Domain.PatientPortal.Enums;

namespace LabFlow.Domain.PatientPortal.Entities;

/// <summary>
/// One analysis of an <see cref="AnalysisRequest"/>. Part of that aggregate: it is created and changed only
/// through the root, so its constructor and state changes are internal; the root checks the rules.
/// </summary>
public sealed class RequestedAnalysis
{
    private RequestedAnalysis() { }

    internal RequestedAnalysis(int analysisTypeId, Priority priority)
    {
        AnalysisTypeId = analysisTypeId;
        Priority = priority;
        Status = RequestedAnalysisStatus.Requested;
    }

    public int Id { get; private set; }

    public int AnalysisRequestId { get; private set; }

    public int AnalysisTypeId { get; private set; }

    public Priority Priority { get; private set; }

    public RequestedAnalysisStatus Status { get; private set; }

    /// <summary>When the analysis was last reopened; empty if it never was.</summary>
    public DateTime? ReopenedAt { get; private set; }

    /// <summary>Not cancelled.</summary>
    public bool IsActive => Status != RequestedAnalysisStatus.Cancelled;

    /// <summary>Completed or cancelled.</summary>
    public bool IsFinal => Status is RequestedAnalysisStatus.Completed or RequestedAnalysisStatus.Cancelled;

    internal void MarkSampleReceived() => Status = RequestedAnalysisStatus.SampleReceived;

    internal void StartProgress() => Status = RequestedAnalysisStatus.InProgress;

    internal void Complete() => Status = RequestedAnalysisStatus.Completed;

    internal void Cancel() => Status = RequestedAnalysisStatus.Cancelled;

    internal void Reopen(DateTime now)
    {
        Status = RequestedAnalysisStatus.InProgress;
        ReopenedAt = now;
    }
}
