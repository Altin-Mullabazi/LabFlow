using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

internal sealed class SampleRepository : ISampleRepository
{
    private readonly LabFlowDbContext _db;

    public SampleRepository(LabFlowDbContext db)
    {
        _db = db;
    }

    public Task<Sample?> GetById(int id) =>
        _db.Set<Sample>().SingleOrDefaultAsync(s => s.Id == id);

    public Task<Sample?> FindByBarcode(string barcode) =>
        _db.Set<Sample>().SingleOrDefaultAsync(s => s.Barcode == barcode.Trim());

    public Task Add(Sample sample)
    {
        _db.Set<Sample>().Add(sample);
        return Task.CompletedTask;
    }
}
