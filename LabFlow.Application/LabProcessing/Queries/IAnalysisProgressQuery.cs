namespace LabFlow.Application.LabProcessing.Queries;

/// <summary>Read-only access to the processing progress of requested analyses for other modules (Patient Portal).</summary>
public interface IAnalysisProgressQuery
{
    /// <summary>
    /// One item for each distinct id given, ordered by id (an id given twice appears once); an id without a process
    /// that is not cancelled is <see cref="ProcessingProgress.NoProcess"/>.
    /// </summary>
    Task<IReadOnlyList<ProgressItem>> GetProgress(IReadOnlyCollection<int> requestedAnalysisIds);
}
