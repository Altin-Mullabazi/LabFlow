using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

internal sealed class AnalysisRequestRepository : IAnalysisRequestRepository
{
    private readonly LabFlowDbContext _db;

    public AnalysisRequestRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<AnalysisRequest?> GetById(int id) =>
        Requests().SingleOrDefaultAsync(r => r.Id == id);

    public Task<AnalysisRequest?> GetByRequestedAnalysisId(int requestedAnalysisId) =>
        Requests().SingleOrDefaultAsync(r => r.Items.Any(i => i.Id == requestedAnalysisId));

    public async Task<IReadOnlyList<AnalysisRequest>> GetByRequestedAnalysisIds(IReadOnlyCollection<int> requestedAnalysisIds)
    {
        var wanted = requestedAnalysisIds.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        return await Requests()
            .Where(r => r.Items.Any(i => wanted.Contains(i.Id)))
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<AnalysisRequest>> FindOpenForPatient(int patientId, DateTime requestedSince) =>
        await Open(Requests().Where(r => r.PatientId == patientId && r.RequestDate >= requestedSince))
            .OrderByDescending(r => r.RequestDate)
            .ThenBy(r => r.Id)
            .ToListAsync();

    public async Task<IReadOnlyList<AnalysisRequest>> ListByPatient(int patientId, bool onlyOpen, int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var query = Requests().Where(r => r.PatientId == patientId);
        if (onlyOpen)
        {
            query = Open(query);
        }

        return await query
            .OrderByDescending(r => r.RequestDate)
            .ThenBy(r => r.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public Task<bool> ExistsForAnalysisType(int analysisTypeId) =>
        _db.Set<RequestedAnalysis>().AnyAsync(i => i.AnalysisTypeId == analysisTypeId);

    public Task Add(AnalysisRequest request)
    {
        _db.Set<AnalysisRequest>().Add(request);
        return Task.CompletedTask;
    }

    // Repositories always load the whole aggregate (DDD 0.5.1): the items come with the root, in the order added.
    private IQueryable<AnalysisRequest> Requests() =>
        _db.Set<AnalysisRequest>().Include(r => r.Items.OrderBy(i => i.Id));

    private static IQueryable<AnalysisRequest> Open(IQueryable<AnalysisRequest> query) =>
        query.Where(r => r.Status != RequestStatus.Completed && r.Status != RequestStatus.Cancelled);
}
