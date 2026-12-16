using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Integration.Concurrency;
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
        var id = await Save(Report.CreateDraft(NewNumber(), requestId, [30, 10, 20]));

        await using var ctx = _db.NewContext();
        var loaded = await Load(ctx, id);
        Assert.Equal(requestId, loaded.RequestId);
        Assert.Equal(ReportStatus.Draft, loaded.Status);
        Assert.Equal(0, loaded.Version);
        Assert.Equal([10, 20, 30], loaded.ResultIds);
        Assert.Equal(3, await CountLinks(ctx, id));
    }

    [Fact]
    public async Task Revoke_increments_the_version_and_leaves_the_links_untouched()
    {
        var report = Report.CreateDraft(NewNumber(), await NewRequestId(), [5, 4]);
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
        Assert.Equal([4, 5], revoked.ResultIds);
        Assert.Equal(2, await CountLinks(check, id));
    }

    [Fact]
    public async Task A_second_issued_report_for_the_same_request_gives_ConflictException()
    {
        var requestId = await NewRequestId();
        await Save(Issued(requestId));

        await Assert.ThrowsAsync<ConflictException>(() => Save(Issued(requestId)));
    }

    [Fact]
    public async Task A_report_for_an_unknown_request_gives_ConflictException()
    {
        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Report.CreateDraft(NewNumber(), int.MaxValue, [1])));
    }

    [Fact]
    public async Task After_revocation_a_new_report_can_be_issued_for_the_same_request()
    {
        var requestId = await NewRequestId();
        var firstId = await Save(Issued(requestId));
        await using (var ctx = _db.NewContext())
        {
            (await Load(ctx, firstId)).Revoke();
            await UnitOfWork(ctx).SaveChanges();
        }

        var secondId = await Save(Issued(requestId));

        Assert.NotEqual(firstId, secondId);
    }

    private static Report Issued(int requestId)
    {
        var report = Report.CreateDraft(NewNumber(), requestId, [1, 2]);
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

    private static string NewNumber() => "RPT-" + Guid.NewGuid().ToString("N")[..12];
}
