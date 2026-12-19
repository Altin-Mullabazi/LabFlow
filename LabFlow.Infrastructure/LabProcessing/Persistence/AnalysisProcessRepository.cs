using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

internal sealed class AnalysisProcessRepository : IAnalysisProcessRepository
{
    private readonly LabFlowDbContext _db;

    public AnalysisProcessRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    private IQueryable<AnalysisProcess> Processes => _db.Set<AnalysisProcess>().Include(p => p.Result);

    public Task<AnalysisProcess?> GetById(int id) =>
        Processes.SingleOrDefaultAsync(p => p.Id == id);

    public Task<AnalysisProcess?> GetByResultId(int resultId) =>
        Processes.SingleOrDefaultAsync(p => p.Result != null && p.Result.Id == resultId);

    public async Task<IReadOnlyList<AnalysisProcess>> ListByResultIds(IReadOnlyCollection<int> resultIds)
    {
        if (resultIds.Count == 0)
        {
            return [];
        }

        return await Processes
            .Where(p => p.Result != null && resultIds.Contains(p.Result.Id))
            .OrderBy(p => p.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<AnalysisProcess>> ListBySample(int sampleId) =>
        await Processes.Where(p => p.SampleId == sampleId).OrderBy(p => p.Id).ToListAsync();

    public async Task<IReadOnlyList<AnalysisProcess>> ListOpenBySample(int sampleId) =>
        await Processes.Where(p => p.SampleId == sampleId && p.IsOpen).OrderBy(p => p.Id).ToListAsync();

    public Task<bool> HasOpenForRequestedAnalysis(int requestedAnalysisId) =>
        _db.Set<AnalysisProcess>().AnyAsync(p => p.RequestedAnalysisId == requestedAnalysisId && p.IsOpen);

    public async Task<IReadOnlyList<AnalysisProcess>> ListPendingValidation(int excludeEmployeeId, int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        return await Processes
            .Where(p => p.Result != null && p.Result.Status == ResultStatus.Entered && p.EmployeeId != excludeEmployeeId)
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<IReadOnlyDictionary<int, AnalysisProcess>> GetNewestActiveByRequestedAnalysisIds(
        IReadOnlyCollection<int> requestedAnalysisIds)
    {
        ArgumentNullException.ThrowIfNull(requestedAnalysisIds);
        if (requestedAnalysisIds.Count == 0)
        {
            return new Dictionary<int, AnalysisProcess>();
        }

        var ids = requestedAnalysisIds.Distinct().ToList();

        // One SQL statement: the newest non-cancelled process id per requested analysis is a subquery.
        var newestIds = _db.Set<AnalysisProcess>()
            .Where(p => ids.Contains(p.RequestedAnalysisId) && p.Status != ProcessStatus.Cancelled)
            .GroupBy(p => p.RequestedAnalysisId)
            .Select(g => g.Max(p => p.Id));

        var newest = await Processes.Where(p => newestIds.Contains(p.Id)).ToListAsync();
        return newest.ToDictionary(p => p.RequestedAnalysisId);
    }

    public async Task<IReadOnlyList<AnalysisProcess>> ListRunningByEmployee(int employeeId) =>
        // No Include: a running process has no result.
        await _db.Set<AnalysisProcess>()
            .Where(p => p.EmployeeId == employeeId
                        && (p.Status == ProcessStatus.Assigned || p.Status == ProcessStatus.Processing))
            .OrderBy(p => p.Id)
            .ToListAsync();

    public Task Add(AnalysisProcess process)
    {
        _db.Set<AnalysisProcess>().Add(process);
        return Task.CompletedTask;
    }
}
