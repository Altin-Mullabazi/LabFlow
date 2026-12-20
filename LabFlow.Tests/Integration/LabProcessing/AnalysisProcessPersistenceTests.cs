using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>The AnalysisProcess aggregate with its Result child and its repository on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisProcessPersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public AnalysisProcessPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_process_is_saved_and_read_back_with_its_result()
    {
        var (sampleId, technician, _) = await Setup();
        var requestedAnalysisId = await NewRequestedAnalysisId();
        var id = await CompletedProcess(sampleId, requestedAnalysisId, technician);

        using var scope = Scope();
        var loaded = await Repository(scope).GetById(id);

        Assert.NotNull(loaded);
        Assert.Equal(sampleId, loaded.SampleId);
        Assert.Equal(requestedAnalysisId, loaded.RequestedAnalysisId);
        Assert.Equal(technician, loaded.EmployeeId);
        Assert.Equal(ProcessStatus.Completed, loaded.Status);
        Assert.Equal(Now.AddMinutes(-30), loaded.StartDate);
        Assert.Equal(Now, loaded.CompletionDate);
        Assert.True(loaded.IsOpen);
        Assert.NotNull(loaded.Result);
        Assert.Equal("5.4", loaded.Result.Value);
        Assert.Equal("mmol/L", loaded.Result.Unit);
        Assert.Equal("3.9-5.6", loaded.Result.NormalRange);
        Assert.Equal("Normal", loaded.Result.Interpretation);
        Assert.Equal(ResultStatus.Entered, loaded.Result.Status);
        Assert.Equal(id, loaded.Result.AnalysisProcessId);

        var resultId = loaded.Result.Id;
        Assert.Equal(id, (await Repository(scope).GetByResultId(resultId))!.Id);
        Assert.Equal([id], (await Repository(scope).ListByResultIds([resultId, int.MaxValue])).Select(p => p.Id));
        Assert.Empty(await Repository(scope).ListByResultIds([]));
        Assert.Equal([id], (await Repository(scope).ListBySample(sampleId)).Select(p => p.Id));
        Assert.All(await Repository(scope).ListBySample(sampleId), p => Assert.NotNull(p.Result));
        Assert.Null(await Repository(scope).GetById(int.MaxValue));
        Assert.Null(await Repository(scope).GetByResultId(int.MaxValue));
    }

    [Fact]
    public async Task Only_one_open_process_per_requested_analysis_but_a_new_one_after_cancel_or_validation()
    {
        var (sampleId, technician, validator) = await Setup();
        var requestedAnalysisId = await NewRequestedAnalysisId();
        var first = await Save(AnalysisProcess.Assign(sampleId, requestedAnalysisId, technician));

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(AnalysisProcess.Assign(sampleId, requestedAnalysisId, technician)));

        await Change(first, p => p.Cancel());
        var second = await Save(AnalysisProcess.Assign(sampleId, requestedAnalysisId, technician));

        await Change(second, p =>
        {
            p.Start(technician, Now.AddMinutes(-30));
            p.RecordResult(technician, "1.0", null, null, null, Now);
        });
        await Change(second, p => p.ValidateResult(validator, Now.AddMinutes(5)));
        var third = await Save(AnalysisProcess.Assign(sampleId, requestedAnalysisId, technician));

        Assert.NotEqual(second, third);
    }

    [Fact]
    public async Task ListOpenBySample_and_HasOpenForRequestedAnalysis_see_only_open_processes()
    {
        var (sampleId, technician, validator) = await Setup();
        var (openRa, cancelledRa, validatedRa) = (await NewRequestedAnalysisId(), await NewRequestedAnalysisId(), await NewRequestedAnalysisId());
        var open = await Save(AnalysisProcess.Assign(sampleId, openRa, technician));
        var cancelled = await Save(AnalysisProcess.Assign(sampleId, cancelledRa, technician));
        await Change(cancelled, p => p.Cancel());
        var validated = await CompletedProcess(sampleId, validatedRa, technician);
        await Change(validated, p => p.ValidateResult(validator, Now.AddMinutes(5)));

        using var scope = Scope();
        var repository = Repository(scope);

        Assert.Equal([open], (await repository.ListOpenBySample(sampleId)).Select(p => p.Id));
        Assert.Equal([open, cancelled, validated], (await repository.ListBySample(sampleId)).Select(p => p.Id));
        Assert.True(await repository.HasOpenForRequestedAnalysis(openRa));
        Assert.False(await repository.HasOpenForRequestedAnalysis(cancelledRa));
        Assert.False(await repository.HasOpenForRequestedAnalysis(validatedRa));
        Assert.False(await repository.HasOpenForRequestedAnalysis(await NewRequestedAnalysisId()));
    }

    [Fact]
    public async Task Changing_only_the_result_increments_the_process_version()
    {
        var (sampleId, technician, _) = await Setup();
        var id = await CompletedProcess(sampleId, await NewRequestedAnalysisId(), technician);
        int versionBefore;

        await using (var ctx = _db.NewContext())
        {
            var process = await ctx.Set<AnalysisProcess>().Include(p => p.Result).SingleAsync(p => p.Id == id);
            versionBefore = process.Version;

            // The domain has no operation that changes only the result, so the child row is changed directly.
            ctx.Entry(process.Result!).Property(r => r.Interpretation).CurrentValue = "Changed directly";
            ctx.ChangeTracker.DetectChanges();
            Assert.Equal(EntityState.Unchanged, ctx.Entry(process).State);
            Assert.Equal(EntityState.Modified, ctx.Entry(process.Result!).State);

            await UnitOfWork(ctx).SaveChanges();
        }

        await using var check = _db.NewContext();
        var saved = await check.Set<AnalysisProcess>().AsNoTracking().Include(p => p.Result).SingleAsync(p => p.Id == id);
        Assert.Equal(versionBefore + 1, saved.Version);
        Assert.Equal("Changed directly", saved.Result!.Interpretation);
    }

    [Fact]
    public async Task Two_validators_at_the_same_time_the_second_gets_ConcurrencyException()
    {
        var (sampleId, technician, validator) = await Setup();
        var otherValidator = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var id = await CompletedProcess(sampleId, await NewRequestedAnalysisId(), technician);

        await using var a = _db.NewContext();
        await using var b = _db.NewContext();
        var processA = await a.Set<AnalysisProcess>().Include(p => p.Result).SingleAsync(p => p.Id == id);
        var processB = await b.Set<AnalysisProcess>().Include(p => p.Result).SingleAsync(p => p.Id == id);

        processA.ValidateResult(validator, Now.AddMinutes(5));
        processB.RejectResult(otherValidator, Now.AddMinutes(6));
        await UnitOfWork(a).SaveChanges();

        await Assert.ThrowsAsync<ConcurrencyException>(() => UnitOfWork(b).SaveChanges());

        await using var check = _db.NewContext();
        var saved = await check.Set<AnalysisProcess>().AsNoTracking().Include(p => p.Result).SingleAsync(p => p.Id == id);
        Assert.Equal(ResultStatus.Validated, saved.Result!.Status);
        Assert.Equal(validator, saved.Result.ValidatedByEmployeeId);
        Assert.False(saved.IsOpen);
    }

    /// <summary>A sample (with its collector), the assigned technician and a validator.</summary>
    private async Task<(int SampleId, int Technician, int Validator)> Setup()
    {
        var technician = await TestEmployees.Create(_db, EmployeeRole.Technician);
        var validator = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);

        var sample = Sample.Collect(await TestReferences.Patient(_db), "Blood", Now.AddHours(-2), technician, "BC-" + Guid.NewGuid().ToString("N")[..16], Now);
        await using var ctx = _db.NewContext();
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();
        return (sample.Id, technician, validator);
    }

    private async Task<int> CompletedProcess(int sampleId, int requestedAnalysisId, int technician)
    {
        var process = AnalysisProcess.Assign(sampleId, requestedAnalysisId, technician);
        process.Start(technician, Now.AddMinutes(-30));
        process.RecordResult(technician, "5.4", "mmol/L", "3.9-5.6", "Normal", Now);
        return await Save(process);
    }

    private async Task<int> Save(AnalysisProcess process)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(process);
        await UnitOfWork(ctx).SaveChanges();
        return process.Id;
    }

    private async Task Change(int id, Action<AnalysisProcess> change)
    {
        await using var ctx = _db.NewContext();
        var process = await ctx.Set<AnalysisProcess>().Include(p => p.Result).SingleAsync(p => p.Id == id);
        change(process);
        await UnitOfWork(ctx).SaveChanges();
    }

    private IServiceScope Scope()
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddLabProcessingInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static IAnalysisProcessRepository Repository(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IAnalysisProcessRepository>();

    /// <summary>A real requested analysis (analysis_process.requested_analysis_id has a foreign key).</summary>
    private Task<int> NewRequestedAnalysisId() => TestReferences.RequestedAnalysis(_db);
}
