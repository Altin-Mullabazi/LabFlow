using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.Events;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.PatientPortal.Entities;

/// <summary>
/// The laboratory report of an analysis request (DDD 1.3, 1.11). Lifecycle: Draft → Issued → Revoked.
/// The results it contains are fixed when the draft is created and never change.
/// </summary>
public class Report : AggregateRoot
{
    private readonly List<ReportResult> _resultLinks = new();

    private Report() { }

    private Report(string reportNumber, int requestId, IEnumerable<int> resultIds)
    {
        ReportNumber = reportNumber;
        RequestId = requestId;
        Status = ReportStatus.Draft;
        _resultLinks.AddRange(resultIds.Select(id => new ReportResult(id)));
    }

    public string ReportNumber { get; private set; } = null!;

    public int RequestId { get; private set; }

    public ReportStatus Status { get; private set; }

    /// <summary>Set when issued; kept after revocation.</summary>
    public DateTime? IssuedAt { get; private set; }

    /// <summary>Set when issued; kept after revocation.</summary>
    public string? DocumentLocation { get; private set; }

    /// <summary>Ids of the LabProcessing Results in this report, ascending.</summary>
    public IReadOnlyList<int> ResultIds => _resultLinks.Select(l => l.ResultId).Order().ToList();

    public static Report CreateDraft(string reportNumber, int requestId, IEnumerable<int> resultIds)
    {
        if (string.IsNullOrWhiteSpace(reportNumber))
        {
            throw new DomainException("The report number is required.");
        }

        var ids = resultIds?.ToList() ?? [];
        if (ids.Count == 0)
        {
            throw new DomainException("A report must contain at least one result.");
        }

        if (ids.Distinct().Count() != ids.Count)
        {
            throw new DomainException("A report cannot contain the same result twice.");
        }

        return new Report(reportNumber, requestId, ids);
    }

    public void Issue(DateTime now, string documentLocation)
    {
        if (Status != ReportStatus.Draft)
        {
            throw new DomainException($"Only a draft report can be issued; this report is {Status}.");
        }

        if (string.IsNullOrWhiteSpace(documentLocation))
        {
            throw new DomainException("The document location is required to issue a report.");
        }

        Status = ReportStatus.Issued;
        IssuedAt = now;
        DocumentLocation = documentLocation;
        AddEvent(new ReportIssued(ReportNumber, RequestId, now));
    }

    public void Revoke()
    {
        if (Status != ReportStatus.Issued)
        {
            throw new DomainException($"Only an issued report can be revoked; this report is {Status}.");
        }

        Status = ReportStatus.Revoked;
    }
}
