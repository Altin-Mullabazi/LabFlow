namespace LabFlow.Application.PatientPortal.Queries;

/// <summary>Read-only access to requested analyses for other modules (Lab Processing).</summary>
public interface IRequestedAnalysisQuery
{
    /// <summary>The requested analysis, or null if there is none with that id.</summary>
    Task<RequestedAnalysisInfo?> GetRequestedAnalysis(int requestedAnalysisId);

    /// <summary>The requested analyses with the given ids, ordered by id; ids that do not exist are left out.</summary>
    Task<IReadOnlyList<RequestedAnalysisInfo>> GetRequestedAnalyses(IReadOnlyCollection<int> ids);
}
