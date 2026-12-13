namespace LabFlow.Domain.PatientPortal.Entities;

/// <summary>
/// Link from a <see cref="Report"/> to one Result of LabProcessing, by id only. Part of the Report aggregate:
/// created only by <see cref="Report.CreateDraft"/> and never changed afterwards (DDD 0.5.3).
/// </summary>
public sealed class ReportResult
{
    private ReportResult() { }

    internal ReportResult(int resultId)
    {
        ResultId = resultId;
    }

    public int ResultId { get; private set; }
}
