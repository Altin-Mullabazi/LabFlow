namespace LabFlow.Application.LabProcessing.Queries;

/// <summary>Read-only access to validated results for other modules (Patient Portal). No authorization, no side effects.</summary>
public interface IResultQuery
{
    /// <summary>
    /// For each requested analysis whose newest process that is not cancelled has a Validated result, that result.
    /// An older validated result replaced by a newer process is not returned; ids without one are not in the dictionary.
    /// </summary>
    Task<IReadOnlyDictionary<int, ResultInfo>> GetValidatedResults(IReadOnlyCollection<int> requestedAnalysisIds);

    /// <summary>
    /// The Validated results with these ids, also older ones replaced by a newer process (for earlier reports),
    /// ordered by result id. Ids that do not exist or are not Validated are left out.
    /// </summary>
    Task<IReadOnlyList<ResultInfo>> GetResults(IReadOnlyCollection<int> resultIds);
}
