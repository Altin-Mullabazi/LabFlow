using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

internal sealed class AnalysisTypeRepository : IAnalysisTypeRepository
{
    private readonly LabFlowDbContext _db;

    public AnalysisTypeRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<AnalysisType?> GetById(int id) =>
        _db.Set<AnalysisType>().SingleOrDefaultAsync(t => t.Id == id);

    public async Task<IReadOnlyList<AnalysisType>> GetByIds(IEnumerable<int> ids)
    {
        var wanted = ids.Distinct().ToList();
        return await _db.Set<AnalysisType>().Where(t => wanted.Contains(t.Id)).OrderBy(t => t.Id).ToListAsync();
    }

    public Task<AnalysisType?> GetByCode(string code) =>
        _db.Set<AnalysisType>().SingleOrDefaultAsync(t => t.Code == code.Trim());

    public async Task<IReadOnlyList<AnalysisType>> List() =>
        await _db.Set<AnalysisType>().OrderBy(t => t.Name).ThenBy(t => t.Id).ToListAsync();

    public Task Add(AnalysisType analysisType)
    {
        _db.Set<AnalysisType>().Add(analysisType);
        return Task.CompletedTask;
    }
}
