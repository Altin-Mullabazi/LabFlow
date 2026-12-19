using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>ResultService and the pending-validation query with the real infrastructure on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class ResultServicePersistenceTests
{
    private static int _nextRequestedAnalysisId = Random.Shared.Next(100_000_000, 200_000_000);

    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public ResultServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Assign_start_record_and_validate_with_the_real_services_then_a_new_assignment_is_allowed()
    {
        var (sampleId, requestedAnalysisId, technician, managerId, processId, resultId) = await RecordedResult();
        var validator = await _scenario.ActiveEmployee();

        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(resultId);

        await using (var check = _db.NewContext())
        {
            var process = await Load(check, processId);
            Assert.Equal(ProcessStatus.Completed, process.Status);
            Assert.False(process.IsOpen);
            Assert.Equal(ResultStatus.Validated, process.Result!.Status);
            Assert.Equal(validator, process.Result.ValidatedByEmployeeId);
            Assert.Equal(_scenario.Now, process.Result.ValidatedAt);
            Assert.Equal("5.4", process.Result.Value);
            Assert.Equal(SampleStatus.Processing, (await check.Set<Sample>().AsNoTracking().SingleAsync(s => s.Id == sampleId)).Status);

            var audit = await check.Set<AuditEntry>().AsNoTracking()
                .Where(e => e.EntityType == nameof(Result) && e.EntityId == resultId)
                .OrderBy(e => e.Id)
                .Select(e => new { e.Action, e.EmployeeId })
                .ToListAsync();
            Assert.Equal([new { Action = "ResultRecorded", EmployeeId = (int?)technician }, new { Action = "ResultValidated", EmployeeId = (int?)validator }], audit);
        }

        var newProcessId = await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technician);
        Assert.NotEqual(processId, newProcessId);
    }

    [Fact]
    public async Task After_reject_the_process_is_closed_and_a_new_assignment_is_allowed()
    {
        var (sampleId, requestedAnalysisId, technician, managerId, processId, resultId) = await RecordedResult();
        var validator = await _scenario.ActiveEmployee();

        await _scenario.Service<ResultService>(validator, Roles.Technician).RejectResult(resultId);

        await using (var check = _db.NewContext())
        {
            var process = await Load(check, processId);
            Assert.False(process.IsOpen);
            Assert.Equal(ResultStatus.Rejected, process.Result!.Status);
            Assert.Equal(validator, process.Result.ValidatedByEmployeeId);
        }

        var newProcessId = await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technician);
        Assert.NotEqual(processId, newProcessId);
    }

    [Fact]
    public async Task Two_validations_of_the_same_result_at_the_same_time_the_second_gets_ConcurrencyException()
    {
        var (_, _, _, _, processId, resultId) = await RecordedResult();
        var first = await _scenario.ActiveEmployee();
        var second = await _scenario.ActiveEmployee();

        // Both validators load and validate the result before either saves: the audit row is recorded just
        // before SaveChanges, so a barrier there makes the race certain instead of left to timing.
        using var barrier = new Barrier(2);
        IAuditLog Gate(IAuditLog inner) => new BarrierAuditLog(inner, barrier);
        using var scopeA = _scenario.Scope(first, Roles.Technician, Gate);
        using var scopeB = _scenario.Scope(second, Roles.Technician, Gate);

        var outcomes = await Task.WhenAll(
            Task.Run(() => LabProcessingScenario.Capture(() => scopeA.ServiceProvider.GetRequiredService<ResultService>().ValidateResult(resultId))),
            Task.Run(() => LabProcessingScenario.Capture(() => scopeB.ServiceProvider.GetRequiredService<ResultService>().ValidateResult(resultId))));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConcurrencyException);

        var winner = outcomes[0] is null ? first : second;
        await using var check = _db.NewContext();
        var process = await Load(check, processId);
        Assert.Equal(ResultStatus.Validated, process.Result!.Status);
        Assert.Equal(winner, process.Result.ValidatedByEmployeeId);
        Assert.Equal(1, await check.Set<AuditEntry>().CountAsync(e => e.Action == "ResultValidated" && e.EntityId == resultId));
    }

    [Fact]
    public async Task A_validated_result_does_not_change_in_the_database()
    {
        var (_, _, _, _, processId, resultId) = await RecordedResult();
        var validator = await _scenario.ActiveEmployee();
        var other = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(resultId);
        int versionBefore;
        await using (var ctx = _db.NewContext())
        {
            versionBefore = (await Load(ctx, processId)).Version;
        }

        await Assert.ThrowsAsync<DomainException>(() => _scenario.Service<ResultService>(other, Roles.Technician).RejectResult(resultId));
        await Assert.ThrowsAsync<DomainException>(() => _scenario.Service<ResultService>(other, Roles.Technician).ValidateResult(resultId));

        await using var check = _db.NewContext();
        var process = await Load(check, processId);
        Assert.Equal(ResultStatus.Validated, process.Result!.Status);
        Assert.Equal(validator, process.Result.ValidatedByEmployeeId);
        Assert.Equal(_scenario.Now, process.Result.ValidatedAt);
        Assert.Equal(versionBefore, process.Version);
    }

    [Fact]
    public async Task ListPendingValidation_orders_by_id_pages_and_leaves_out_the_excluded_employee()
    {
        var (sampleId, _) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var a = await TestEmployees.Create(_db);
        var b = await TestEmployees.Create(_db);
        var aEntered = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            aEntered.Add(await SaveProcess(sampleId, a, recordResult: true));
        }

        var bEntered = await SaveProcess(sampleId, b, recordResult: true);
        var aRunning = await SaveProcess(sampleId, a, recordResult: false);
        var aValidated = await SaveProcess(sampleId, a, recordResult: true, validateBy: b);

        using var scope = _scenario.Scope(b, Roles.Technician);
        var repository = scope.ServiceProvider.GetRequiredService<IAnalysisProcessRepository>();

        // Tests of this collection run one at a time, so the table does not change between these calls.
        var all = await repository.ListPendingValidation(b, 1, 10_000);
        Assert.Equal(all.Select(p => p.Id).Order(), all.Select(p => p.Id));
        Assert.All(all, p => Assert.Equal(ResultStatus.Entered, p.Result!.Status));
        Assert.All(all, p => Assert.NotEqual(b, p.EmployeeId));
        var mine = all.Select(p => p.Id).Where(id => id >= aEntered[0]).ToList();
        Assert.Equal(aEntered, mine);
        Assert.DoesNotContain(bEntered, all.Select(p => p.Id));
        Assert.DoesNotContain(aRunning, all.Select(p => p.Id));
        Assert.DoesNotContain(aValidated, all.Select(p => p.Id));

        Assert.Equal(all.Take(2).Select(p => p.Id), (await repository.ListPendingValidation(b, 1, 2)).Select(p => p.Id));
        Assert.Equal(all.Skip(2).Take(2).Select(p => p.Id), (await repository.ListPendingValidation(b, 2, 2)).Select(p => p.Id));
        Assert.Empty(await repository.ListPendingValidation(b, all.Count + 1, 1));

        var forA = await repository.ListPendingValidation(a, 1, 10_000);
        Assert.Contains(bEntered, forA.Select(p => p.Id));
        Assert.DoesNotContain(aEntered[0], forA.Select(p => p.Id));
    }

    /// <summary>Assign → Start → RecordResult with the real services, on real Patient Portal data.</summary>
    private async Task<(int SampleId, int RequestedAnalysisId, int Technician, int ManagerId, int ProcessId, int ResultId)> RecordedResult()
    {
        var (sampleId, requestedAnalysisId) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var technician = await _scenario.ActiveEmployee();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);

        var processId = await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technician);
        await _scenario.Service<AnalysisProcessService>(technician, Roles.Technician).StartProcess(processId);
        var resultId = await _scenario.Service<ResultService>(technician, Roles.Technician)
            .RecordResult(processId, "5.4", "mmol/L", "3.9-5.6", "Normal");

        return (sampleId, requestedAnalysisId, technician, managerId, processId, resultId);
    }

    private async Task<int> SaveProcess(int sampleId, int technician, bool recordResult, int? validateBy = null)
    {
        var process = AnalysisProcess.Assign(sampleId, Interlocked.Increment(ref _nextRequestedAnalysisId), technician);
        process.Start(technician, _scenario.Now.AddHours(-1));
        if (recordResult)
        {
            process.RecordResult(technician, "1.0", null, null, null, _scenario.Now);
        }

        if (validateBy is int validator)
        {
            process.ValidateResult(validator, _scenario.Now);
        }

        await using var ctx = _db.NewContext();
        ctx.Add(process);
        await UnitOfWork(ctx).SaveChanges();
        return process.Id;
    }

    private static Task<AnalysisProcess> Load(TestDbContext ctx, int processId) =>
        ctx.Set<AnalysisProcess>().AsNoTracking().Include(p => p.Result).SingleAsync(p => p.Id == processId);

    /// <summary>Waits for the other caller at the audit call, which comes right before SaveChanges.</summary>
    private sealed class BarrierAuditLog(IAuditLog inner, Barrier barrier) : IAuditLog
    {
        public void Record(string action, string entityType, int? entityId, string? details = null)
        {
            inner.Record(action, entityType, entityId, details);
            if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("The other validator did not reach the save.");
            }
        }
    }
}
