using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>The analysis type catalog. Changes are saved by <c>IUnitOfWork.SaveChanges</c>, not by the repository.</summary>
public interface IAnalysisTypeRepository
{
    Task<AnalysisType?> GetById(int id);

    /// <summary>The types with the given ids; ids that do not exist are left out.</summary>
    Task<IReadOnlyList<AnalysisType>> GetByIds(IEnumerable<int> ids);

    Task<AnalysisType?> GetByCode(string code);

    /// <summary>All analysis types, ordered by name.</summary>
    Task<IReadOnlyList<AnalysisType>> List();

    Task Add(AnalysisType analysisType);
}
