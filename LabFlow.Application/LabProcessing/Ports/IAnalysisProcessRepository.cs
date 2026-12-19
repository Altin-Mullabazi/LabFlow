using LabFlow.Domain.LabProcessing.Entities;

namespace LabFlow.Application.LabProcessing.Ports;

/// <summary>
/// Analysis processes, always loaded with their <see cref="Result"/>.
/// Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.
/// </summary>
public interface IAnalysisProcessRepository
{
    Task<AnalysisProcess?> GetById(int id);

    Task<AnalysisProcess?> GetByResultId(int resultId);

    Task<IReadOnlyList<AnalysisProcess>> ListByResultIds(IReadOnlyCollection<int> resultIds);

    Task<IReadOnlyList<AnalysisProcess>> ListBySample(int sampleId);

    /// <summary>The processes of the sample that are still open (<see cref="AnalysisProcess.IsOpen"/>).</summary>
    Task<IReadOnlyList<AnalysisProcess>> ListOpenBySample(int sampleId);

    Task<bool> HasOpenForRequestedAnalysis(int requestedAnalysisId);

    /// <summary>
    /// The processes whose result is Entered (waiting for validation), except those of
    /// <paramref name="excludeEmployeeId"/>, ordered by id; <paramref name="page"/> starts at 1.
    /// </summary>
    Task<IReadOnlyList<AnalysisProcess>> ListPendingValidation(int excludeEmployeeId, int page, int pageSize);

    /// <summary>
    /// For each requested analysis, its newest process that is not cancelled (highest id), with its result.
    /// Ids without such a process are not in the dictionary. One query for all ids.
    /// </summary>
    Task<IReadOnlyDictionary<int, AnalysisProcess>> GetNewestActiveByRequestedAnalysisIds(
        IReadOnlyCollection<int> requestedAnalysisIds);

    /// <summary>
    /// The processes of the employee that are Assigned or Processing (they have no result yet), ordered by id.
    /// Not paged on purpose: the priority (Urgent) comes from the Patient Portal, so the worklist order
    /// "Urgent first, then by id" and its paging are done by the service over the whole running work of one
    /// employee, which is small.
    /// </summary>
    Task<IReadOnlyList<AnalysisProcess>> ListRunningByEmployee(int employeeId);

    Task Add(AnalysisProcess process);
}
