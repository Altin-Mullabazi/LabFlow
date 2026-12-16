using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.PatientPortal.Entities;

/// <summary>
/// A patient's request for one or more analyses (DDD 1.3, 1.11). The request starts Registered and its
/// analyses Requested; the status of the request follows from the status of its analyses (see
/// <see cref="Recompute"/>): InProgress once work has started, Completed when every active analysis is
/// Completed, Cancelled when none is active. Cancelled is final. A completed analysis can be reopened,
/// and then only a result validated after the reopening completes it again.
/// </summary>
public class AnalysisRequest : AggregateRoot
{
    private readonly List<RequestedAnalysis> _items = new();

    private AnalysisRequest() { }

    private AnalysisRequest(int patientId, DateTime requestDate, string clinicalNotes)
    {
        PatientId = patientId;
        RequestDate = requestDate;
        ClinicalNotes = clinicalNotes;
        Status = RequestStatus.Registered;
    }

    public int PatientId { get; private set; }

    public DateTime RequestDate { get; private set; }

    public RequestStatus Status { get; private set; }

    /// <summary>Empty when no notes were given; never null.</summary>
    public string ClinicalNotes { get; private set; } = null!;

    public IReadOnlyList<RequestedAnalysis> Items => _items.AsReadOnly();

    /// <summary>Ids of the analyses that are not cancelled, in the order they were requested.</summary>
    public IReadOnlyList<int> ActiveItemIds => _items.Where(i => i.IsActive).Select(i => i.Id).ToList();

    public static AnalysisRequest Create(
        int patientId, DateTime now, string? clinicalNotes,
        IEnumerable<(int AnalysisTypeId, Priority Priority)> items)
    {
        var requested = items?.ToList() ?? [];
        if (requested.Count == 0)
        {
            throw new DomainException("A request must contain at least one analysis.");
        }

        foreach (var (_, priority) in requested)
        {
            if (!Enum.IsDefined(priority))
            {
                throw new DomainException($"Unknown priority: {(int)priority}.");
            }
        }

        var request = new AnalysisRequest(patientId, now, clinicalNotes ?? "");
        request._items.AddRange(requested.Select(i => new RequestedAnalysis(i.AnalysisTypeId, i.Priority)));
        return request;
    }

    /// <summary>Cancels the request and every analysis that is not final; completed analyses stay completed.</summary>
    public void Cancel()
    {
        if (Status is not (RequestStatus.Registered or RequestStatus.InProgress))
        {
            throw new DomainException($"Only a registered or in-progress request can be cancelled; this request is {Status}.");
        }

        foreach (var item in _items.Where(i => !i.IsFinal))
        {
            item.Cancel();
        }

        Status = RequestStatus.Cancelled;
    }

    public void CancelItem(int requestedAnalysisId)
    {
        var item = Item(requestedAnalysisId);
        if (item.IsFinal)
        {
            throw new DomainException($"The analysis {requestedAnalysisId} is {item.Status} and cannot be cancelled.");
        }

        item.Cancel();
        Recompute();
    }

    /// <summary>Opens a completed analysis again (e.g. to repeat it); a completed request becomes InProgress.</summary>
    public void Reopen(int requestedAnalysisId, DateTime now)
    {
        if (Status == RequestStatus.Cancelled)
        {
            throw new DomainException("A cancelled request cannot be reopened.");
        }

        var item = Item(requestedAnalysisId);
        if (item.Status != RequestedAnalysisStatus.Completed)
        {
            throw new DomainException($"Only a completed analysis can be reopened; the analysis {requestedAnalysisId} is {item.Status}.");
        }

        item.Reopen(now);
        Recompute();
    }

    /// <summary>
    /// The sample for the given analysis types arrived: their Requested analyses become SampleReceived.
    /// Analyses in any other status are left as they are, so calling it again changes nothing.
    /// </summary>
    public void MarkSampleReceived(IEnumerable<int> analysisTypeIds)
    {
        var types = analysisTypeIds?.ToHashSet() ?? [];
        foreach (var item in _items.Where(i => i.Status == RequestedAnalysisStatus.Requested && types.Contains(i.AnalysisTypeId)))
        {
            item.MarkSampleReceived();
        }
    }

    /// <summary>
    /// Applies the progress reported by Lab Processing, keyed by requested analysis id. Ids that are not in
    /// this request and cancelled analyses are skipped; a cancelled request is not changed at all.
    /// A validated result completes an analysis only if it was validated after the analysis was last reopened;
    /// a completed analysis is never moved back by a later progress report.
    /// </summary>
    public void ApplyProgress(IReadOnlyDictionary<int, ProgressInfo> progress)
    {
        ArgumentNullException.ThrowIfNull(progress);

        if (Status == RequestStatus.Cancelled)
        {
            return;
        }

        foreach (var item in _items.Where(i => i.IsActive))
        {
            if (!progress.TryGetValue(item.Id, out var info) || info is null)
            {
                continue;
            }

            switch (info.Progress)
            {
                case AnalysisProgress.ResultValidated:
                    if (item.ReopenedAt is null || info.ChangedAt > item.ReopenedAt)
                    {
                        item.Complete();
                    }
                    break;

                case AnalysisProgress.Processing:
                case AnalysisProgress.ResultEntered:
                case AnalysisProgress.ResultRejected:
                    if (item.Status != RequestedAnalysisStatus.Completed)
                    {
                        item.StartProgress();
                    }
                    break;

                // NoProcess, Assigned: nothing to change yet.
            }
        }

        Recompute();
    }

    /// <summary>Throws unless the request is completed and has at least one active analysis.</summary>
    public void EnsureCanBeReported()
    {
        if (Status != RequestStatus.Completed)
        {
            throw new DomainException($"Only a completed request can be reported; this request is {Status}.");
        }

        if (!_items.Any(i => i.IsActive))
        {
            throw new DomainException("A request without active analyses cannot be reported.");
        }
    }

    private RequestedAnalysis Item(int requestedAnalysisId) =>
        _items.SingleOrDefault(i => i.Id == requestedAnalysisId)
        ?? throw new DomainException($"The analysis {requestedAnalysisId} is not part of this request.");

    /// <summary>Derives the status of the request from its analyses. Cancelled is final.</summary>
    private void Recompute()
    {
        if (Status == RequestStatus.Cancelled)
        {
            return;
        }

        var active = _items.Where(i => i.IsActive).ToList();
        if (active.Count == 0)
        {
            Status = RequestStatus.Cancelled;
        }
        else if (active.All(i => i.Status == RequestedAnalysisStatus.Completed))
        {
            Status = RequestStatus.Completed;
        }
        else if (Status == RequestStatus.Registered
                 && active.Any(i => i.Status is RequestedAnalysisStatus.InProgress or RequestedAnalysisStatus.Completed))
        {
            Status = RequestStatus.InProgress;
        }
        else if (Status == RequestStatus.Completed)
        {
            Status = RequestStatus.InProgress;
        }
    }
}
