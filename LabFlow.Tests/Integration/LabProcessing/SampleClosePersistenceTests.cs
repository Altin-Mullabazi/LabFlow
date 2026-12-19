using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>SampleService.CompleteSample and CancelSample with the real services and Patient Portal data on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class SampleClosePersistenceTests
{
    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public SampleClosePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task The_full_flow_ends_with_a_completed_sample()
    {
        var r = await _scenario.RecordResult();
        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(r.ResultId);

        await _scenario.Service<SampleService>(r.ManagerId, Roles.LabEmployee).CompleteSample(r.SampleId);

        await using var check = _db.NewContext();
        Assert.Equal(SampleStatus.Completed, (await LoadSample(check, r.SampleId)).Status);
        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .SingleAsync(e => e.Action == "SampleCompleted" && e.EntityId == r.SampleId);
        Assert.Equal(r.ManagerId, audit.EmployeeId);
    }

    [Fact]
    public async Task An_analysis_cancelled_in_the_Patient_Portal_does_not_block_and_its_process_is_cancelled()
    {
        var (sampleId, requestedAnalysisId) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var technician = await _scenario.ActiveEmployee();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var processId = await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technician);
        await _scenario.Service<AnalysisProcessService>(technician, Roles.Technician).StartProcess(processId);
        await CancelInPatientPortal(requestedAnalysisId);

        await _scenario.Service<SampleService>(managerId, Roles.LabEmployee).CompleteSample(sampleId);

        await using var check = _db.NewContext();
        Assert.Equal(SampleStatus.Completed, (await LoadSample(check, sampleId)).Status);
        var process = await check.Set<AnalysisProcess>().AsNoTracking().SingleAsync(p => p.Id == processId);
        Assert.Equal(ProcessStatus.Cancelled, process.Status);
        Assert.False(process.IsOpen);
    }

    [Fact]
    public async Task An_open_process_blocks_and_nothing_is_saved()
    {
        var r = await _scenario.RecordResult(); // result entered, waiting for validation

        var ex = await Assert.ThrowsAsync<LabFlow.Domain.Shared.DomainException>(() =>
            _scenario.Service<SampleService>(r.ManagerId, Roles.LabEmployee).CompleteSample(r.SampleId));

        Assert.Contains(r.ProcessId.ToString(), ex.Message);
        await using var check = _db.NewContext();
        Assert.Equal(SampleStatus.Processing, (await LoadSample(check, r.SampleId)).Status);
        Assert.False(await check.Set<AuditEntry>().AnyAsync(e => e.Action == "SampleCompleted" && e.EntityId == r.SampleId));
    }

    [Fact]
    public async Task CancelSample_cancels_the_sample_and_its_running_processes_together()
    {
        var (sampleId, requestedAnalysisId) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var technician = await _scenario.ActiveEmployee();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var processId = await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technician);
        var versionBefore = await ProcessVersion(processId);

        await _scenario.Service<SampleService>(managerId, Roles.LabEmployee).CancelSample(sampleId);

        await using var check = _db.NewContext();
        Assert.Equal(SampleStatus.Cancelled, (await LoadSample(check, sampleId)).Status);
        var process = await check.Set<AnalysisProcess>().AsNoTracking().SingleAsync(p => p.Id == processId);
        Assert.Equal(ProcessStatus.Cancelled, process.Status);
        Assert.False(process.IsOpen);
        Assert.Equal(versionBefore + 1, process.Version);
        Assert.Equal(1, await check.Set<AuditEntry>().CountAsync(e => e.Action == "SampleCancelled" && e.EntityId == sampleId));
    }

    [Fact]
    public async Task CompleteSample_fails_with_ConcurrencyException_when_an_assignment_commits_in_between()
    {
        var r = await _scenario.RecordResult();
        var validator = await _scenario.ActiveEmployee();
        await _scenario.Service<ResultService>(validator, Roles.Technician).ValidateResult(r.ResultId);
        var otherAnalysis = await NewRequestedAnalysisOfSamePatient(r.SampleId);

        // CompleteSample loads the sample and stops at the audit call, right before SaveChanges.
        using var reached = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        using var completeScope = _scenario.Scope(r.ManagerId, Roles.LabEmployee, inner => new PausingAuditLog(inner, reached, release));
        var completing = Task.Run(() => completeScope.ServiceProvider.GetRequiredService<SampleService>().CompleteSample(r.SampleId));
        Assert.True(await reached.WaitAsync(TimeSpan.FromSeconds(30)), "CompleteSample did not reach the save.");

        // Meanwhile another assignment on the same sample commits (it touches the sample).
        var newProcessId = await _scenario.Service<AnalysisProcessService>(r.ManagerId, Roles.LabEmployee)
            .AssignAnalysis(r.SampleId, otherAnalysis, r.Technician);

        release.Release();
        await Assert.ThrowsAsync<ConcurrencyException>(() => completing);

        await using var check = _db.NewContext();
        Assert.Equal(SampleStatus.Processing, (await LoadSample(check, r.SampleId)).Status);
        Assert.True((await check.Set<AnalysisProcess>().AsNoTracking().SingleAsync(p => p.Id == newProcessId)).IsOpen);
    }

    private async Task CancelInPatientPortal(int requestedAnalysisId)
    {
        await using var ctx = _db.NewContext();
        var request = await ctx.Set<AnalysisRequest>().Include(q => q.Items)
            .SingleAsync(q => q.Items.Any(i => i.Id == requestedAnalysisId));
        request.CancelItem(requestedAnalysisId);
        await UnitOfWork(ctx).SaveChanges();
    }

    /// <summary>A new request (one Blood analysis) for the patient of the sample.</summary>
    private async Task<int> NewRequestedAnalysisOfSamePatient(int sampleId)
    {
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        await using var ctx = _db.NewContext();
        var sample = await LoadSample(ctx, sampleId);
        var request = AnalysisRequest.Create(sample.PatientId, TestPatientPortal.RequestedAt, "", [(typeId, Priority.Routine)]);
        ctx.Add(request);
        await UnitOfWork(ctx).SaveChanges();
        return request.Items.Single().Id;
    }

    private async Task<int> ProcessVersion(int processId)
    {
        await using var ctx = _db.NewContext();
        return (await ctx.Set<AnalysisProcess>().AsNoTracking().SingleAsync(p => p.Id == processId)).Version;
    }

    private static Task<Sample> LoadSample(TestDbContext ctx, int sampleId) =>
        ctx.Set<Sample>().AsNoTracking().SingleAsync(s => s.Id == sampleId);

    /// <summary>Signals that the caller reached the audit call (right before SaveChanges) and waits to be released.</summary>
    private sealed class PausingAuditLog(IAuditLog inner, SemaphoreSlim reached, SemaphoreSlim release) : IAuditLog
    {
        public void Record(string action, string entityType, int? entityId, string? details = null)
        {
            inner.Record(action, entityType, entityId, details);
            reached.Release();
            if (!release.Wait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("The test did not release the paused save.");
            }
        }
    }
}
