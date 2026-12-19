using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>IResultQuery, IAnalysisProgressQuery and the newest-process lookup on PostgreSQL, after real service flows.</summary>
[Collection(PostgreSqlCollection.Name)]
public class LabProcessingQueriesPersistenceTests
{
    private static int _nextRequestedAnalysisId = Random.Shared.Next(200_000_000, 300_000_000);

    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public LabProcessingQueriesPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task After_assign_start_record_and_validate_the_result_and_progress_are_visible()
    {
        var r = await _scenario.RecordResult();
        Assert.Equal([new ProgressItem(r.RequestedAnalysisId, ProcessingProgress.ResultEntered, null)],
            await Progress().GetProgress([r.RequestedAnalysisId]));
        Assert.Empty(await Results().GetValidatedResults([r.RequestedAnalysisId]));

        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(r.ResultId);

        var expected = new ResultInfo(r.ResultId, r.RequestedAnalysisId, r.ProcessId, "5.4", "mmol/L", "3.9-5.6", "Normal", _scenario.Now);
        var validated = await Results().GetValidatedResults([r.RequestedAnalysisId]);
        Assert.Equal(expected, Assert.Single(validated).Value);
        Assert.Equal(r.RequestedAnalysisId, Assert.Single(validated).Key);
        Assert.Equal([expected], await Results().GetResults([r.ResultId]));
        Assert.Equal([new ProgressItem(r.RequestedAnalysisId, ProcessingProgress.ResultValidated, _scenario.Now)],
            await Progress().GetProgress([r.RequestedAnalysisId]));
    }

    [Fact]
    public async Task After_validate_and_a_new_assignment_the_old_result_is_only_returned_by_GetResults()
    {
        var r = await _scenario.RecordResult();
        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(r.ResultId);

        await _scenario.Service<AnalysisProcessService>(r.ManagerId, Roles.LabEmployee)
            .AssignAnalysis(r.SampleId, r.RequestedAnalysisId, r.Technician);

        Assert.Equal([new ProgressItem(r.RequestedAnalysisId, ProcessingProgress.Assigned, null)],
            await Progress().GetProgress([r.RequestedAnalysisId]));
        Assert.Empty(await Results().GetValidatedResults([r.RequestedAnalysisId]));
        Assert.Equal([r.ResultId], (await Results().GetResults([r.ResultId])).Select(i => i.ResultId));
    }

    [Fact]
    public async Task After_reject_and_a_new_assignment_progress_is_Assigned_and_no_result_is_returned()
    {
        var r = await _scenario.RecordResult();
        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).RejectResult(r.ResultId);
        Assert.Equal([new ProgressItem(r.RequestedAnalysisId, ProcessingProgress.ResultRejected, null)],
            await Progress().GetProgress([r.RequestedAnalysisId]));

        await _scenario.Service<AnalysisProcessService>(r.ManagerId, Roles.LabEmployee)
            .AssignAnalysis(r.SampleId, r.RequestedAnalysisId, r.Technician);

        Assert.Equal([new ProgressItem(r.RequestedAnalysisId, ProcessingProgress.Assigned, null)],
            await Progress().GetProgress([r.RequestedAnalysisId]));
        Assert.Empty(await Results().GetValidatedResults([r.RequestedAnalysisId]));
        Assert.Empty(await Results().GetResults([r.ResultId])); // rejected, never validated
    }

    [Fact]
    public async Task GetNewestActive_finds_the_newest_non_cancelled_process_of_several_analyses_in_one_call()
    {
        var (sampleId, _) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var technician = await TestEmployees.Create(_db);
        var validator = await TestEmployees.Create(_db); // validated_by_employee_id has a foreign key to employee
        var (a, b, c, none) = (NewId(), NewId(), NewId(), NewId());

        // a: validated, then a newer process in progress → the newer one.
        await Save(sampleId, a, technician, p => Complete(p, technician, validateBy: validator));
        var aNewest = await Save(sampleId, a, technician, p => p.Start(technician, _scenario.Now));
        // b: one entered result, then a newer cancelled process → the entered one.
        var bNewest = await Save(sampleId, b, technician, p => Complete(p, technician));
        await Save(sampleId, b, technician, p => p.Cancel());
        // c: only cancelled → missing.
        await Save(sampleId, c, technician, p => p.Cancel());

        using var scope = _scenario.Scope(technician, Roles.Technician);
        var newest = await scope.ServiceProvider.GetRequiredService<IAnalysisProcessRepository>()
            .GetNewestActiveByRequestedAnalysisIds([a, b, c, none, a]);

        Assert.Equal([a, b], newest.Keys.Order());
        Assert.Equal(aNewest, newest[a].Id);
        Assert.Equal(ProcessStatus.Processing, newest[a].Status);
        Assert.Equal(bNewest, newest[b].Id);
        Assert.Equal(ResultStatus.Entered, newest[b].Result!.Status); // the result is loaded
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IAnalysisProcessRepository>()
            .GetNewestActiveByRequestedAnalysisIds([]));
    }

    private void Complete(AnalysisProcess p, int technician, int? validateBy = null)
    {
        p.Start(technician, _scenario.Now.AddHours(-1));
        p.RecordResult(technician, "1.0", null, null, null, _scenario.Now);
        if (validateBy is int validator)
        {
            p.ValidateResult(validator, _scenario.Now);
        }
    }

    private async Task<int> Save(int sampleId, int requestedAnalysisId, int technician, Action<AnalysisProcess> change)
    {
        var process = AnalysisProcess.Assign(sampleId, requestedAnalysisId, technician);
        change(process);
        await using var ctx = _db.NewContext();
        ctx.Add(process);
        await UnitOfWork(ctx).SaveChanges();
        return process.Id;
    }

    private IResultQuery Results() => _scenario.Service<IResultQuery>(0, Roles.Technician);

    private IAnalysisProgressQuery Progress() => _scenario.Service<IAnalysisProgressQuery>(0, Roles.Technician);

    private static int NewId() => Interlocked.Increment(ref _nextRequestedAnalysisId);
}
