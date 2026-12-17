using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

internal sealed class ReportRepository : IReportRepository
{
    private readonly LabFlowDbContext _db;

    public ReportRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<Report?> GetById(int id) =>
        Reports().SingleOrDefaultAsync(r => r.Id == id);

    public Task<bool> HasIssuedForRequest(int requestId) =>
        _db.Set<Report>().AnyAsync(r => r.RequestId == requestId && r.Status == ReportStatus.Issued);

    public async Task<IReadOnlyList<Report>> ListByRequest(int requestId) =>
        await Reports()
            .Where(r => r.RequestId == requestId)
            .OrderByDescending(r => r.Id)
            .ToListAsync();

    public async Task<IReadOnlyList<Report>> ListIssuedByPatient(int patientId) =>
        await Reports()
            .Where(r => r.Status == ReportStatus.Issued
                        && _db.Set<AnalysisRequest>().Any(a => a.Id == r.RequestId && a.PatientId == patientId))
            .OrderByDescending(r => r.IssuedAt)
            .ThenByDescending(r => r.Id)
            .ToListAsync();

    public Task Add(Report report)
    {
        _db.Set<Report>().Add(report);
        return Task.CompletedTask;
    }

    // Repositories always load the whole aggregate (DDD 0.5.1): the result links come with the root.
    private IQueryable<Report> Reports() =>
        _db.Set<Report>().Include(ReportConfiguration.ResultLinksField);
}
