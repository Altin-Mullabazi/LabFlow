using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.PatientPortal.Tokens;

/// <summary>
/// Report numbers <c>RPT-{year}-{number}</c>, the number from the PostgreSQL sequence <c>report_number_seq</c> padded to
/// 5 digits. The sequence is shared by all years and never restarts, so a number is unique even across years and under
/// parallel calls; numbers taken by a failed issue are skipped (gaps are allowed).
/// </summary>
internal sealed class ReportNumberGenerator : IReportNumberGenerator
{
    private readonly LabFlowDbContext _db;

    public ReportNumberGenerator(LabFlowDbContext db)
    {
        _db = db;
    }

    public async Task<string> Next(int year)
    {
        var number = await _db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{LabFlowDbContext.ReportNumberSequence}') AS \"Value\"")
            .SingleAsync();

        return $"RPT-{year}-{number:D5}";
    }
}
