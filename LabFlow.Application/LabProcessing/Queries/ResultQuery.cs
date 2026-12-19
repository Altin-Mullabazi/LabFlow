using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;

namespace LabFlow.Application.LabProcessing.Queries;

internal sealed class ResultQuery : IResultQuery
{
    private readonly IAnalysisProcessRepository _processes;

    public ResultQuery(IAnalysisProcessRepository processes)
    {
        _processes = processes;
    }

    public async Task<IReadOnlyDictionary<int, ResultInfo>> GetValidatedResults(IReadOnlyCollection<int> requestedAnalysisIds)
    {
        ArgumentNullException.ThrowIfNull(requestedAnalysisIds);
        if (requestedAnalysisIds.Count == 0)
        {
            return new Dictionary<int, ResultInfo>();
        }

        var newest = await _processes.GetNewestActiveByRequestedAnalysisIds(requestedAnalysisIds);
        return newest.Values
            .Where(IsValidated)
            .ToDictionary(p => p.RequestedAnalysisId, ToInfo);
    }

    public async Task<IReadOnlyList<ResultInfo>> GetResults(IReadOnlyCollection<int> resultIds)
    {
        ArgumentNullException.ThrowIfNull(resultIds);
        if (resultIds.Count == 0)
        {
            return [];
        }

        var processes = await _processes.ListByResultIds(resultIds.Distinct().ToList());
        return processes
            .Where(IsValidated)
            .Select(ToInfo)
            .OrderBy(r => r.ResultId)
            .ToList();
    }

    private static bool IsValidated(AnalysisProcess p) => p.Result?.Status == ResultStatus.Validated;

    private static ResultInfo ToInfo(AnalysisProcess p)
    {
        var r = p.Result!;
        return new ResultInfo(r.Id, p.RequestedAnalysisId, p.Id, r.Value, r.Unit, r.NormalRange, r.Interpretation,
            r.ValidatedAt!.Value);
    }
}
