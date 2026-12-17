using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.Shared;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

/// <summary>
/// Barcodes <c>S-{year}-{number}</c>, the number from the PostgreSQL sequence <c>sample_barcode_seq</c> padded to
/// 6 digits. The sequence is shared by all years and never restarts, so a barcode is unique even across years and
/// under parallel calls; numbers taken by a failed registration are skipped (gaps are allowed).
/// </summary>
internal sealed class BarcodeGenerator : IBarcodeGenerator
{
    private readonly LabFlowDbContext _db;
    private readonly IClock _clock;

    public BarcodeGenerator(LabFlowDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<string> Next()
    {
        var number = await _db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{LabFlowDbContext.SampleBarcodeSequence}') AS \"Value\"")
            .SingleAsync();

        return $"S-{_clock.UtcNow.Year}-{number:D6}";
    }
}
