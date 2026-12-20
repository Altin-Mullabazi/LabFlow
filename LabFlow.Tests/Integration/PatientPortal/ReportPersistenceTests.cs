using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>
/// The Report aggregate on a real PostgreSQL: the report_results link table, Version on Revoke,
/// and the filtered unique index (one Issued report per request). Criteria of the DDD 0.5.3 prototype.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class ReportPersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 30, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public ReportPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_report_is_saved_and_read_back_with_its_result_ids()
    {
        var requestId = await NewRequestId();
        var r = await Results(3);
        var id = await Save(Report.CreateDraft(NewNumber(), requestId, [r[2], r[0], r[1]]));

        await using var ctx = _db.NewContext();
        var loaded = await Load(ctx, id);
        Assert.Equal(requestId, loaded.RequestId);
        Assert.Equal(ReportStatus.Draft, loaded.Status);
        Assert.Equal(0, loaded.Version);
        Assert.Equal([r[0], r[1], r[2]], loaded.ResultIds);
        Assert.Equal(3, await CountLinks(ctx, id));
    }

    [Fact]
    public async Task Revoke_increments_the_version_and_leaves_the_links_untouched()
    {
        var r = await Results(2);
        var report = Report.CreateDraft(NewNumber(), await NewRequestId(), [r[1], r[0]]);
        report.Issue(Now, "reports/x");
        var id = await Save(report);

        await using (var ctx = _db.NewContext())
        {
            var loaded = await Load(ctx, id);
            loaded.Revoke();
            await UnitOfWork(ctx).SaveChanges();
        }

        await using var check = _db.NewContext();
        var revoked = await Load(check, id);
        Assert.Equal(ReportStatus.Revoked, revoked.Status);
        Assert.Equal(1, revoked.Version);
        Assert.Equal(Now, revoked.IssuedAt);
        Assert.Equal("reports/x", revoked.DocumentLocation);
        Assert.Equal([r[0], r[1]], revoked.ResultIds);
        Assert.Equal(2, await CountLinks(check, id));
    }

    [Fact]
    public async Task A_second_issued_report_for_the_same_request_gives_ConflictException()
    {
        var requestId = await NewRequestId();
        var results = await Results(2);
        await Save(Issued(requestId, results));
        var second = Issued(requestId, results);

        await Assert.ThrowsAsync<ConflictException>(() => Save(second));
    }

    [Fact]
    public async Task A_report_for_an_unknown_request_gives_ConflictException()
    {
        var r = await Results(1); // a real result, so the conflict comes from request_id

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Report.CreateDraft(NewNumber(), int.MaxValue, [r[0]])));
    }

    [Fact]
    public async Task After_revocation_a_new_report_can_be_issued_for_the_same_request()
    {
        var requestId = await NewRequestId();
        var results = await Results(2);
        var firstId = await Save(Issued(requestId, results));
        await using (var ctx = _db.NewContext())
        {
            (await Load(ctx, firstId)).Revoke();
            await UnitOfWork(ctx).SaveChanges();
        }

        var secondId = await Save(Issued(requestId, results));

        Assert.NotEqual(firstId, secondId);
    }

    private static Report Issued(int requestId, IReadOnlyList<int> results)
    {
        var report = Report.CreateDraft(NewNumber(), requestId, [results[0], results[1]]);
        report.Issue(Now, "reports/x");
        return report;
    }

    private async Task<int> Save(Report report)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(report);
        await UnitOfWork(ctx).SaveChanges();
        return report.Id;
    }

    // Repositories always load the whole aggregate (DDD 0.5.1): the links come with the root.
    private static Task<Report> Load(TestDbContext ctx, int id) =>
        ctx.Set<Report>().Include("_resultLinks").SingleAsync(r => r.Id == id);

    private static Task<int> CountLinks(TestDbContext ctx, int reportId) =>
        ctx.Set<ReportResult>().CountAsync(l => EF.Property<int>(l, "ReportId") == reportId);

    // report.request_id has a foreign key to analysis_request, so every report needs a real request.
    private Task<int> NewRequestId() => TestPatientPortal.CreateRequest(_db);

    // report_results.result_id has a foreign key to result, so the links need real results (ids ascending).
    private Task<IReadOnlyList<int>> Results(int count) => TestReferences.Results(_db, count);

    private static string NewNumber() => "RPT-" + Guid.NewGuid().ToString("N")[..12];
}
