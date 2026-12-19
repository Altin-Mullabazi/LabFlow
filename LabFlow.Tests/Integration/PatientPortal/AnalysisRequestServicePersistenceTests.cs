using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>
/// AnalysisRequestService with the real infrastructure on PostgreSQL, and with the real Lab Processing services where
/// the progress of an analysis matters. Each caller has its own DI scope (DbContext and unit of work).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisRequestServicePersistenceTests
{
    private const string Reason = "Instrument calibration was wrong";

    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public AnalysisRequestServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task CreateRequest_saves_the_request_with_its_audit_row_and_GetRequest_reads_it_back()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var cbc = await TestPatientPortal.CreateAnalysisType(_db);
        var glucose = await TestPatientPortal.CreateAnalysisType(_db);
        var employeeId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);

        var requestId = await _scenario.Service<AnalysisRequestService>(employeeId, Roles.LabEmployee).CreateRequest(patientId,
            [new NewRequestedAnalysis(cbc, Priority.Routine), new NewRequestedAnalysis(glucose, Priority.Urgent)], " fasting ");

        var detail = await _scenario.Service<AnalysisRequestService>(employeeId, Roles.LabEmployee).GetRequest(requestId);
        Assert.Equal((requestId, patientId, _scenario.Now, "Registered", " fasting "),
            (detail.RequestId, detail.PatientId, detail.RequestDate, detail.Status, detail.ClinicalNotes));
        Assert.Equal(
            [("Routine", "Requested", "Complete blood count", "Blood"), ("Urgent", "Requested", "Complete blood count", "Blood")],
            detail.Analyses.Select(a => (a.Priority, a.Status, a.Name, a.RequiredSampleType)));
        var saved = await Load(requestId);
        Assert.Equal(saved.Items.Select(i => i.Id), detail.Analyses.Select(a => a.RequestedAnalysisId));
        Assert.Equal([cbc, glucose], saved.Items.Select(i => i.AnalysisTypeId));
        Assert.All(detail.Analyses, a => Assert.StartsWith("T", a.Code));

        await using var check = _db.NewContext();
        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .SingleAsync(e => e.Action == "Request.Create" && e.EntityId == requestId);
        Assert.Equal((nameof(AnalysisRequest), (int?)employeeId), (audit.EntityType, audit.EmployeeId));

        var summaries = await _scenario.Service<AnalysisRequestService>(employeeId, Roles.LabEmployee)
            .ListRequestsByPatient(patientId, onlyOpen: true, page: 1, pageSize: 20);
        Assert.Equal([requestId], summaries.Select(s => s.RequestId));
    }

    [Fact]
    public async Task Reopen_after_a_real_validation_is_saved_with_its_audit_row_in_the_same_transaction()
    {
        // Assign → start → record → validate with the real Lab Processing services, then the Patient Portal
        // recalculates the request from the real progress query and the analysis is reopened.
        var recorded = await _scenario.RecordResult();
        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(recorded.ResultId);
        var requestId = await RequestIdOf(recorded.RequestedAnalysisId);

        await _scenario.Service<AnalysisRequestService>(recorded.ManagerId, Roles.LabEmployee).RecalculateRequestStatus(requestId);
        var completed = await Load(requestId);
        Assert.Equal(RequestStatus.Completed, completed.Status);

        var adminId = await TestEmployees.Create(_db, EmployeeRole.Administrator);
        await _scenario.Service<AnalysisRequestService>(adminId, Roles.Administrator)
            .ReopenRequestedAnalysis(recorded.RequestedAnalysisId, "  " + Reason + "  ");

        var reopened = await Load(requestId);
        var item = reopened.Items.Single();
        Assert.Equal(RequestStatus.InProgress, reopened.Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, item.Status);
        Assert.Equal(_scenario.Now, item.ReopenedAt);
        Assert.Equal(completed.Version + 1, reopened.Version);

        await using (var check = _db.NewContext())
        {
            var audit = await check.Set<AuditEntry>().AsNoTracking()
                .SingleAsync(e => e.Action == "RequestedAnalysis.Reopen" && e.EntityId == recorded.RequestedAnalysisId);
            Assert.Equal((nameof(RequestedAnalysis), (int?)adminId, Reason), (audit.EntityType, audit.EmployeeId, audit.Details));
        }

        // The old validation does not complete the reopened analysis again.
        await _scenario.Service<AnalysisRequestService>(adminId, Roles.Administrator).RecalculateRequestStatus(requestId);
        Assert.Equal(RequestStatus.InProgress, (await Load(requestId)).Status);
    }

    [Fact]
    public async Task A_refused_reopen_leaves_neither_the_change_nor_an_audit_row()
    {
        var requestId = await TestPatientPortal.CreateRequest(_db);
        var itemId = (await Load(requestId)).Items.Single().Id;
        var adminId = await TestEmployees.Create(_db, EmployeeRole.Administrator);

        await Assert.ThrowsAsync<LabFlow.Domain.Shared.DomainException>(() =>
            _scenario.Service<AnalysisRequestService>(adminId, Roles.Administrator).ReopenRequestedAnalysis(itemId, Reason));

        Assert.Equal(0, (await Load(requestId)).Version);
        await using var check = _db.NewContext();
        Assert.False(await check.Set<AuditEntry>().AnyAsync(e => e.Action == "RequestedAnalysis.Reopen" && e.EntityId == itemId));
    }

    [Fact]
    public async Task Concurrent_reopen_and_cancel_of_the_same_request_one_succeeds_and_the_other_gets_a_conflict()
    {
        var (requestId, completedItem) = await InProgressRequestWithOneCompletedAnalysis();
        var adminA = await TestEmployees.Create(_db, EmployeeRole.Administrator);
        var adminB = await TestEmployees.Create(_db, EmployeeRole.Administrator);

        // Both callers load and change the request before either saves: the audit row is recorded just before
        // SaveChanges, so a barrier there makes the race certain instead of left to timing.
        using var barrier = new Barrier(2);
        IAuditLog Gate(IAuditLog inner) => new BarrierAuditLog(inner, barrier);
        using var scopeA = _scenario.Scope(adminA, Roles.Administrator, Gate);
        using var scopeB = _scenario.Scope(adminB, Roles.Administrator, Gate);
        var reopen = scopeA.ServiceProvider.GetRequiredService<AnalysisRequestService>();
        var cancel = scopeB.ServiceProvider.GetRequiredService<AnalysisRequestService>();

        var outcomes = await Task.WhenAll(
            Task.Run(() => LabProcessingScenario.Capture(() => reopen.ReopenRequestedAnalysis(completedItem, Reason))),
            Task.Run(() => LabProcessingScenario.Capture(() => cancel.CancelRequest(requestId))));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConcurrencyException or ConflictException);

        var saved = await Load(requestId);
        await using var check = _db.NewContext();
        var reopenAudits = await check.Set<AuditEntry>()
            .CountAsync(e => e.Action == "RequestedAnalysis.Reopen" && e.EntityId == completedItem);
        var cancelAudits = await check.Set<AuditEntry>().CountAsync(e => e.Action == "Request.Cancel" && e.EntityId == requestId);
        Assert.Equal(2, saved.Version); // 1 after the setup, 2 after the one change that won

        if (outcomes[0] is null)
        {
            Assert.Equal(RequestStatus.InProgress, saved.Status);
            Assert.Equal(RequestedAnalysisStatus.InProgress, saved.Items.Single(i => i.Id == completedItem).Status);
            Assert.Equal((1, 0), (reopenAudits, cancelAudits));
        }
        else
        {
            Assert.Equal(RequestStatus.Cancelled, saved.Status);
            Assert.Equal(RequestedAnalysisStatus.Completed, saved.Items.Single(i => i.Id == completedItem).Status);
            Assert.Equal((0, 1), (reopenAudits, cancelAudits));
        }
    }

    /// <summary>A request with two analyses; the first is completed (version 1), the second still requested.</summary>
    private async Task<(int RequestId, int CompletedItemId)> InProgressRequestWithOneCompletedAnalysis()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var a = await TestPatientPortal.CreateAnalysisType(_db);
        var b = await TestPatientPortal.CreateAnalysisType(_db);
        var request = AnalysisRequest.Create(patientId, _scenario.Now.AddDays(-1), "", [(a, Priority.Routine), (b, Priority.Routine)]);
        await using (var ctx = _db.NewContext())
        {
            ctx.Add(request);
            await UnitOfWork(ctx).SaveChanges();
        }

        await using (var ctx = _db.NewContext())
        {
            var loaded = await ctx.Set<AnalysisRequest>().Include(r => r.Items).SingleAsync(r => r.Id == request.Id);
            var first = loaded.Items.OrderBy(i => i.Id).First().Id;
            loaded.ApplyProgress(new Dictionary<int, ProgressInfo>
            {
                [first] = new(AnalysisProgress.ResultValidated, _scenario.Now.AddHours(-1))
            });
            await UnitOfWork(ctx).SaveChanges();
            Assert.Equal(RequestStatus.InProgress, loaded.Status);
            return (loaded.Id, first);
        }
    }

    private async Task<int> RequestIdOf(int requestedAnalysisId)
    {
        await using var ctx = _db.NewContext();
        return (await ctx.Set<AnalysisRequest>().AsNoTracking().SingleAsync(r => r.Items.Any(i => i.Id == requestedAnalysisId))).Id;
    }

    private async Task<AnalysisRequest> Load(int requestId)
    {
        await using var ctx = _db.NewContext();
        return await ctx.Set<AnalysisRequest>().AsNoTracking().Include(r => r.Items).SingleAsync(r => r.Id == requestId);
    }

    /// <summary>Waits for the other caller at the audit call, which comes right before SaveChanges.</summary>
    private sealed class BarrierAuditLog(IAuditLog inner, Barrier barrier) : IAuditLog
    {
        public void Record(string action, string entityType, int? entityId, string? details = null)
        {
            inner.Record(action, entityType, entityId, details);
            if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("The other caller did not reach the save.");
            }
        }
    }
}
