using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>
/// Reports. Every read returns the whole aggregate, with its <see cref="Report.ResultIds"/>.
/// Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.
/// </summary>
public interface IReportRepository
{
    Task<Report?> GetById(int id);

    /// <summary>True when the request has a report in the Issued status (revoked reports do not count).</summary>
    Task<bool> HasIssuedForRequest(int requestId);

    /// <summary>All reports of the request, in any status, newest first (by id, descending).</summary>
    Task<IReadOnlyList<Report>> ListByRequest(int requestId);

    /// <summary>
    /// The Issued reports of the patient's analysis requests, ordered by issue date (newest first), then by id
    /// (descending). The patient is found through the request the report belongs to.
    /// </summary>
    Task<IReadOnlyList<Report>> ListIssuedByPatient(int patientId);

    Task Add(Report report);
}
