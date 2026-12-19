using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;

namespace LabFlow.Application.LabProcessing.Queries;

internal sealed class AnalysisProgressQuery : IAnalysisProgressQuery
{
    private readonly IAnalysisProcessRepository _processes;

    public AnalysisProgressQuery(IAnalysisProcessRepository processes)
    {
        _processes = processes;
    }

    public async Task<IReadOnlyList<ProgressItem>> GetProgress(IReadOnlyCollection<int> requestedAnalysisIds)
    {
        ArgumentNullException.ThrowIfNull(requestedAnalysisIds);
        if (requestedAnalysisIds.Count == 0)
        {
            return [];
        }

        var newest = await _processes.GetNewestActiveByRequestedAnalysisIds(requestedAnalysisIds);
        return requestedAnalysisIds
            .Distinct()
            .Order()
            .Select(id => newest.TryGetValue(id, out var process)
                ? ToItem(process)
                : new ProgressItem(id, ProcessingProgress.NoProcess, null))
            .ToList();
    }

    private static ProgressItem ToItem(AnalysisProcess p) => p.Status switch
    {
        ProcessStatus.Assigned => new(p.RequestedAnalysisId, ProcessingProgress.Assigned, null),
        ProcessStatus.Processing => new(p.RequestedAnalysisId, ProcessingProgress.Processing, null),
        ProcessStatus.Completed => p.Result switch
        {
            null => throw new InvalidOperationException(
                $"Analysis process {p.Id} is Completed but has no result; a completed process always has one."),
            { Status: ResultStatus.Entered } => new(p.RequestedAnalysisId, ProcessingProgress.ResultEntered, null),
            { Status: ResultStatus.Validated } r => new(p.RequestedAnalysisId, ProcessingProgress.ResultValidated, r.ValidatedAt),
            { Status: ResultStatus.Rejected } => new(p.RequestedAnalysisId, ProcessingProgress.ResultRejected, null),
            _ => throw new InvalidOperationException($"Unknown result status {p.Result.Status}.")
        },
        _ => throw new InvalidOperationException(
            $"Analysis process {p.Id} is {p.Status}; only processes that are not cancelled have a progress.")
    };
}
