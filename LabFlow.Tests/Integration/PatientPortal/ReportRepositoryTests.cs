using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>The Report repository on a real PostgreSQL, resolved through dependency injection.</summary>
[Collection(PostgreSqlCollection.Name)]
public class ReportRepositoryTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public ReportRepositoryTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task GetById_returns_the_report_with_its_result_ids()
    {
        var requestId = await TestPatientPortal.CreateRequest(_db);
        var r = await Results(3);
        var report = Report.CreateDraft(NewNumber(), requestId, [r[2], r[0], r[1]]);
        await Save(report);

        using var read = Scope();
        var loaded = await Repository(read).GetById(report.Id);

        Assert.NotNull(loaded);
        Assert.Equal(report.ReportNumber, loaded.ReportNumber);
        Assert.Equal(requestId, loaded.RequestId);
        Assert.Equal(ReportStatus.Draft, loaded.Status);
        Assert.Equal([r[0], r[1], r[2]], loaded.ResultIds);
        Assert.Null(await Repository(read).GetById(int.MaxValue));
    }

    [Fact]
    public async Task HasIssuedForRequest_is_true_only_while_a_report_is_issued()
    {
        var requestId = await TestPatientPortal.CreateRequest(_db);
        var report = Report.CreateDraft(NewNumber(), requestId, [(await Results(1))[0]]);
        await Save(report);

        Assert.False(await HasIssued(requestId)); // Draft

        await Change(report.Id, r => r.Issue(Now, "reports/x"));
        Assert.True(await HasIssued(requestId));

        await Change(report.Id, r => r.Revoke());
        Assert.False(await HasIssued(requestId));

        Assert.False(await HasIssued(int.MaxValue));
    }

    [Fact]
    public async Task ListByRequest_returns_every_status_newest_first()
    {
        var requestId = await TestPatientPortal.CreateRequest(_db);
        var otherRequestId = await TestPatientPortal.CreateRequest(_db);
        var results = await Results(2);
        var revoked = await Save(Issued(requestId, Now, results));
        await Change(revoked, r => r.Revoke());
        var issued = await Save(Issued(requestId, Now.AddHours(1), results));
        var draft = await Save(Report.CreateDraft(NewNumber(), requestId, [results[1], results[0]]));
        await Save(Report.CreateDraft(NewNumber(), otherRequestId, [results[0]]));

        using var read = Scope();
        var reports = await Repository(read).ListByRequest(requestId);

        Assert.Equal([draft, issued, revoked], reports.Select(r => r.Id));
        Assert.Equal(
            [ReportStatus.Draft, ReportStatus.Issued, ReportStatus.Revoked],
            reports.Select(r => r.Status));
        Assert.Equal([results[0], results[1]], reports[0].ResultIds);
        Assert.Empty(await Repository(read).ListByRequest(int.MaxValue));
    }

    [Fact]
    public async Task ListIssuedByPatient_returns_only_the_patients_issued_reports_newest_first()
    {
        // At most one Issued report per request, so each issued report gets its own request of the patient.
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var otherPatientRequest = await TestPatientPortal.CreateRequest(_db);
        var results = await Results(2);

        var oldest = await Save(Issued(await CreateRequest(patientId), Now.AddDays(-2), results));
        var sameTimeFirst = await Save(Issued(await CreateRequest(patientId), Now, results));
        var revokedRequest = await CreateRequest(patientId);
        var revoked = await Save(Issued(revokedRequest, Now.AddDays(1), results));
        await Change(revoked, r => r.Revoke());
        var sameTimeSecond = await Save(Issued(await CreateRequest(patientId), Now, results));
        await Save(Report.CreateDraft(NewNumber(), revokedRequest, [results[0]]));
        await Save(Issued(otherPatientRequest, Now.AddDays(2), results));

        using var read = Scope();
        var reports = await Repository(read).ListIssuedByPatient(patientId);

        Assert.Equal([sameTimeSecond, sameTimeFirst, oldest], reports.Select(r => r.Id));
        Assert.All(reports, r => Assert.Equal(ReportStatus.Issued, r.Status));
        Assert.All(reports, r => Assert.Equal([results[0], results[1]], r.ResultIds));
        Assert.Empty(await Repository(read).ListIssuedByPatient(int.MaxValue));
    }

    /// <summary>An issued report linking the two results in reverse order (the ids are read back sorted).</summary>
    private static Report Issued(int requestId, DateTime issuedAt, IReadOnlyList<int> results)
    {
        var report = Report.CreateDraft(NewNumber(), requestId, [results[1], results[0]]);
        report.Issue(issuedAt, "reports/" + report.ReportNumber);
        return report;
    }

    // report_results.result_id has a foreign key to result, so the links need real results (ids ascending).
    private Task<IReadOnlyList<int>> Results(int count) => TestReferences.Results(_db, count);

    /// <summary>A registered request of the given patient for one new analysis type.</summary>
    private async Task<int> CreateRequest(int patientId)
    {
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        var request = AnalysisRequest.Create(patientId, Now, "", [(typeId, Priority.Routine)]);
        await using var ctx = _db.NewContext();
        ctx.Add(request);
        await UnitOfWork(ctx).SaveChanges();
        return request.Id;
    }

    private async Task<int> Save(Report report)
    {
        using var scope = Scope();
        await Repository(scope).Add(report);
        await UnitOfWork(Context(scope)).SaveChanges();
        return report.Id;
    }

    private async Task Change(int reportId, Action<Report> change)
    {
        using var scope = Scope();
        var loaded = (await Repository(scope).GetById(reportId))!;
        change(loaded);
        await UnitOfWork(Context(scope)).SaveChanges();
    }

    private async Task<bool> HasIssued(int requestId)
    {
        using var scope = Scope();
        return await Repository(scope).HasIssuedForRequest(requestId);
    }

    private IServiceScope Scope()
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static TestDbContext Context(IServiceScope scope) =>
        (TestDbContext)scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();

    private static IReportRepository Repository(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IReportRepository>();

    private static string NewNumber() => "RPT-" + Guid.NewGuid().ToString("N")[..12];
}
