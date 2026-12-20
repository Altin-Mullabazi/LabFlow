using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.Enums;

namespace LabFlow.Application.PatientPortal.Queries;

/// <summary>
/// Reads requested analyses with two repository calls whatever the number of ids: one for the requests
/// that contain them and one for their analysis types (no N+1).
/// </summary>
internal sealed class RequestedAnalysisQuery : IRequestedAnalysisQuery
{
    private readonly IAnalysisRequestRepository _requests;
    private readonly IAnalysisTypeRepository _analysisTypes;

    public RequestedAnalysisQuery(IAnalysisRequestRepository requests, IAnalysisTypeRepository analysisTypes)
    {
        _requests = requests;
        _analysisTypes = analysisTypes;
    }

    public async Task<RequestedAnalysisInfo?> GetRequestedAnalysis(int requestedAnalysisId) =>
        (await GetRequestedAnalyses([requestedAnalysisId])).SingleOrDefault();

    public async Task<IReadOnlyList<RequestedAnalysisInfo>> GetRequestedAnalyses(IReadOnlyCollection<int> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var wanted = ids.ToHashSet();
        if (wanted.Count == 0)
        {
            return [];
        }

        var requests = await _requests.GetByRequestedAnalysisIds(wanted);
        var found = requests
            .SelectMany(r => r.Items.Where(i => wanted.Contains(i.Id)).Select(i => (Request: r, Item: i)))
            .ToList();
        if (found.Count == 0)
        {
            return [];
        }

        var types = (await _analysisTypes.GetByIds(found.Select(f => f.Item.AnalysisTypeId).Distinct()))
            .ToDictionary(t => t.Id);

        return found
            .OrderBy(f => f.Item.Id)
            .Select(f => new RequestedAnalysisInfo(
                f.Item.Id,
                f.Request.Id,
                f.Request.PatientId,
                f.Item.AnalysisTypeId,
                types[f.Item.AnalysisTypeId].RequiredSampleType,
                ToInfo(f.Item.Priority),
                ToInfo(f.Item.Status),
                types[f.Item.AnalysisTypeId].Code,
                types[f.Item.AnalysisTypeId].Name))
            .ToList();
    }

    private static AnalysisPriorityInfo ToInfo(Priority priority) => priority switch
    {
        Priority.Routine => AnalysisPriorityInfo.Routine,
        Priority.Urgent => AnalysisPriorityInfo.Urgent,
        _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, "Unknown priority.")
    };

    private static RequestedAnalysisStatusInfo ToInfo(RequestedAnalysisStatus status) => status switch
    {
        RequestedAnalysisStatus.Requested => RequestedAnalysisStatusInfo.Requested,
        RequestedAnalysisStatus.SampleReceived => RequestedAnalysisStatusInfo.SampleReceived,
        RequestedAnalysisStatus.InProgress => RequestedAnalysisStatusInfo.InProgress,
        RequestedAnalysisStatus.Completed => RequestedAnalysisStatusInfo.Completed,
        RequestedAnalysisStatus.Cancelled => RequestedAnalysisStatusInfo.Cancelled,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown requested analysis status.")
    };
}
