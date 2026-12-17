using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>
/// Analysis requests. Every read returns the whole aggregate, with its <see cref="AnalysisRequest.Items"/>.
/// Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.
/// </summary>
public interface IAnalysisRequestRepository
{
    Task<AnalysisRequest?> GetById(int id);

    /// <summary>The request that contains the requested analysis with the given id.</summary>
    Task<AnalysisRequest?> GetByRequestedAnalysisId(int requestedAnalysisId);

    /// <summary>
    /// The requests that contain any of the requested analyses with the given ids, each once, ordered by id;
    /// ids that do not exist are left out. One query, whatever the number of ids.
    /// </summary>
    Task<IReadOnlyList<AnalysisRequest>> GetByRequestedAnalysisIds(IReadOnlyCollection<int> requestedAnalysisIds);

    /// <summary>
    /// The patient's requests that are not Completed or Cancelled and were made at or after
    /// <paramref name="requestedSince"/>, newest first.
    /// </summary>
    Task<IReadOnlyList<AnalysisRequest>> FindOpenForPatient(int patientId, DateTime requestedSince);

    /// <summary>
    /// One page of the patient's requests, ordered by request date (newest first), then by id.
    /// <paramref name="page"/> starts at 1. With <paramref name="onlyOpen"/>, Completed and Cancelled requests are left out.
    /// </summary>
    Task<IReadOnlyList<AnalysisRequest>> ListByPatient(int patientId, bool onlyOpen, int page, int pageSize);

    /// <summary>True when any request (in any status) contains an analysis of the given type.</summary>
    Task<bool> ExistsForAnalysisType(int analysisTypeId);

    Task Add(AnalysisRequest request);
}
