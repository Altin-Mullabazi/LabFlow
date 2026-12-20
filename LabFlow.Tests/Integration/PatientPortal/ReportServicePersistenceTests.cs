using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.Events;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>
/// ReportService with the real infrastructure on PostgreSQL. The reports refer to real validated Results, created with
/// the real Lab Processing services, so they stay valid once report_results.result_id gets its foreign key.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class ReportServicePersistenceTests
{
    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;
    private readonly FakeSmsSender _sms = new();

    public ReportServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task IssueReport_saves_the_issued_report_with_its_result_ids_audit_row_and_a_new_request_version()
    {
        var (requestId, resultId, managerId) = await ValidatedRequest();
        var versionBefore = (await LoadRequest(requestId)).Version;

        var reportId = await ReportServiceIn(_scenario.Scope(managerId, Roles.LabEmployee)).IssueReport(requestId);

        await using var check = _db.NewContext();
        var report = await check.Set<Report>().AsNoTracking().Include("_resultLinks").SingleAsync(r => r.Id == reportId);
        Assert.Equal((requestId, ReportStatus.Issued, (DateTime?)_scenario.Now), (report.RequestId, report.Status, report.IssuedAt));
        Assert.Matches(@"^RPT-2026-\d{5,}$", report.ReportNumber);
        Assert.Equal($"reports/{report.ReportNumber}", report.DocumentLocation);
        Assert.Equal([resultId], report.ResultIds);

        var request = await LoadRequest(requestId);
        Assert.Equal(RequestStatus.Completed, request.Status); // repaired from the real progress by the issue
        Assert.True(request.Version > versionBefore);

        var audit = await check.Set<AuditEntry>().AsNoTracking().SingleAsync(e => e.Action == "Report.Issue" && e.EntityId == reportId);
        Assert.Equal((nameof(Report), (int?)managerId), (audit.EntityType, audit.EmployeeId));

        var listed = await ReportServiceIn(_scenario.Scope(managerId, Roles.LabEmployee)).GetRequestReports(requestId);
        Assert.Equal([reportId], listed.Select(r => r.ReportId));
        Assert.Equal([resultId], listed[0].ResultIds);
    }

    [Fact]
    public async Task IssueReport_through_the_real_publisher_sends_exactly_one_SMS_to_a_verified_patient()
    {
        var (requestId, _, managerId) = await ValidatedRequest();
        await using (var ctx = _db.NewContext())
        {
            var patientId = (await ctx.Set<AnalysisRequest>().SingleAsync(r => r.Id == requestId)).PatientId;
            (await ctx.Set<Patient>().SingleAsync(p => p.Id == patientId)).VerifyPhone(_scenario.Now);
            await ctx.SaveChangesAsync();
        }

        await ReportServiceIn(_scenario.Scope(managerId, Roles.LabEmployee), events: RealPublisherWithReportIssuedHandler())
            .IssueReport(requestId);

        Assert.Equal(ReportIssuedHandler.NotificationText, Assert.Single(_sms.Sent).Message);
    }

    /// <summary>The real InProcessEventPublisher with only ReportIssuedHandler, sending through <see cref="_sms"/>.</summary>
    private IEventPublisher RealPublisherWithReportIssuedHandler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddSingleton<ISmsSender>(_sms);
        services.AddSingleton<IEventPublisher, InProcessEventPublisher>();
        services.AddPatientPortalInfrastructure();
        services.AddEventHandler<ReportIssued, ReportIssuedHandler>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true })
            .GetRequiredService<IEventPublisher>();
    }

    [Fact]
    public async Task Two_parallel_IssueReport_for_the_same_request_exactly_one_succeeds()
    {
        var (requestId, _, managerId) = await ValidatedRequest();

        // Both callers load the request and pass every check before either saves.
        using var barrier = new Barrier(2);
        using var scopeA = _scenario.Scope(managerId, Roles.LabEmployee);
        using var scopeB = _scenario.Scope(managerId, Roles.LabEmployee);
        var a = ReportServiceIn(scopeA, barrier);
        var b = ReportServiceIn(scopeB, barrier);

        var outcomes = await Task.WhenAll(
            Task.Run(() => LabProcessingScenario.Capture(() => a.IssueReport(requestId))),
            Task.Run(() => LabProcessingScenario.Capture(() => b.IssueReport(requestId))));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConflictException or ConcurrencyException);

        await using var check = _db.NewContext();
        Assert.Equal(1, await check.Set<Report>().CountAsync(r => r.RequestId == requestId && r.Status == ReportStatus.Issued));
        Assert.Equal(1, await check.Set<AuditEntry>().CountAsync(e => e.Action == "Report.Issue" && e.Details!.StartsWith($"Request {requestId},")));
    }

    [Fact]
    public async Task IssueReport_in_parallel_with_a_reopen_of_the_same_request_exactly_one_fails_with_a_conflict()
    {
        var (requestId, _, managerId) = await ValidatedRequest();
        // The scenario publishes no events, so store the Completed status first: only a completed analysis can be reopened.
        await _scenario.Service<AnalysisRequestService>(managerId, Roles.LabEmployee).RecalculateRequestStatus(requestId);
        var requestedAnalysisId = (await LoadRequest(requestId)).Items.Single().Id;
        var adminId = await TestEmployees.Create(_db, EmployeeRole.Administrator);

        // The issue waits after its checks (at the number), the reopen after its checks (at the audit, just before its
        // save): both have loaded the request at the same version before either saves.
        using var barrier = new Barrier(2);
        using var issueScope = _scenario.Scope(managerId, Roles.LabEmployee);
        using var reopenScope = _scenario.Scope(adminId, Roles.Administrator, inner => new BarrierAuditLog(inner, barrier));
        var issue = ReportServiceIn(issueScope, barrier);
        var reopen = reopenScope.ServiceProvider.GetRequiredService<AnalysisRequestService>();

        var outcomes = await Task.WhenAll(
            Task.Run(() => LabProcessingScenario.Capture(() => issue.IssueReport(requestId))),
            Task.Run(() => LabProcessingScenario.Capture(() => reopen.ReopenRequestedAnalysis(requestedAnalysisId, "Recheck"))));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConcurrencyException or ConflictException);

        await using var check = _db.NewContext();
        var issuedReports = await check.Set<Report>().CountAsync(r => r.RequestId == requestId && r.Status == ReportStatus.Issued);
        var item = (await LoadRequest(requestId)).Items.Single();
        if (outcomes[0] is null)
        {
            Assert.Equal(1, issuedReports);
            Assert.Equal(RequestedAnalysisStatus.Completed, item.Status);
            Assert.Null(item.ReopenedAt);
        }
        else
        {
            Assert.Equal(0, issuedReports);
            Assert.Equal(RequestedAnalysisStatus.InProgress, item.Status);
            Assert.Equal(_scenario.Now, item.ReopenedAt);
        }
    }

    [Fact]
    public async Task The_number_generator_gives_unique_increasing_numbers_under_parallel_calls()
    {
        var scopes = Enumerable.Range(0, 20).Select(_ => _scenario.Scope(1, Roles.LabEmployee)).ToList();
        try
        {
            var numbers = await Task.WhenAll(scopes.Select(s =>
                Task.Run(() => s.ServiceProvider.GetRequiredService<IReportNumberGenerator>().Next(2026))));

            Assert.Equal(numbers.Length, numbers.Distinct().Count());
            Assert.All(numbers, n => Assert.Matches(@"^RPT-2026-\d{5,}$", n));

            using var later = _scenario.Scope(1, Roles.LabEmployee);
            var next = await later.ServiceProvider.GetRequiredService<IReportNumberGenerator>().Next(2027);
            Assert.StartsWith("RPT-2027-", next);
            Assert.True(SequenceOf(next) > numbers.Max(SequenceOf)); // the sequence is shared by all years
        }
        finally
        {
            scopes.ForEach(s => s.Dispose());
        }
    }

    /// <summary>A request whose only analysis has a real Result validated with the Lab Processing services.</summary>
    private async Task<(int RequestId, int ResultId, int ManagerId)> ValidatedRequest()
    {
        var recorded = await _scenario.RecordResult();
        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(recorded.ResultId);

        await using var ctx = _db.NewContext();
        var requestId = (await ctx.Set<AnalysisRequest>().AsNoTracking()
            .SingleAsync(r => r.Items.Any(i => i.Id == recorded.RequestedAnalysisId))).Id;
        return (requestId, recorded.ResultId, recorded.ManagerId);
    }

    private async Task<AnalysisRequest> LoadRequest(int requestId)
    {
        await using var ctx = _db.NewContext();
        return await ctx.Set<AnalysisRequest>().AsNoTracking().Include(r => r.Items).SingleAsync(r => r.Id == requestId);
    }

    /// <summary>
    /// The real service of the scope with a fake SMS sender (the scenario registers none). With a barrier, its number
    /// generator waits for the other caller first; <paramref name="events"/> replaces the scenario's fake publisher.
    /// </summary>
    private ReportService ReportServiceIn(IServiceScope scope, Barrier? barrier = null, IEventPublisher? events = null)
    {
        var sp = scope.ServiceProvider;
        var numbers = sp.GetRequiredService<IReportNumberGenerator>();
        return new ReportService(
            sp.GetRequiredService<IReportRepository>(),
            sp.GetRequiredService<IAnalysisRequestRepository>(),
            sp.GetRequiredService<IPatientRepository>(),
            sp.GetRequiredService<IAnalysisTypeRepository>(),
            sp.GetRequiredService<IAnalysisProgressQuery>(),
            sp.GetRequiredService<IResultQuery>(),
            barrier is null ? numbers : new BarrierNumberGenerator(numbers, barrier),
            _sms,
            events ?? sp.GetRequiredService<IEventPublisher>(),
            sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ICurrentUser>(),
            sp.GetRequiredService<IAuditLog>());
    }

    private static long SequenceOf(string number) => long.Parse(number[(number.LastIndexOf('-') + 1)..]);

    private sealed class BarrierNumberGenerator(IReportNumberGenerator inner, Barrier barrier) : IReportNumberGenerator
    {
        public Task<string> Next(int year)
        {
            Wait(barrier);
            return inner.Next(year);
        }
    }

    /// <summary>Waits for the other caller at the audit call, which comes right before SaveChanges.</summary>
    private sealed class BarrierAuditLog(IAuditLog inner, Barrier barrier) : IAuditLog
    {
        public void Record(string action, string entityType, int? entityId, string? details = null)
        {
            inner.Record(action, entityType, entityId, details);
            Wait(barrier);
        }
    }

    private static void Wait(Barrier barrier)
    {
        if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("The other caller did not reach the save.");
        }
    }
}
