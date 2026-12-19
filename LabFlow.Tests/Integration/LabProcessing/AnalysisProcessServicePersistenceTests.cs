using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>AnalysisProcessService with the real infrastructure and real Patient Portal data on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisProcessServicePersistenceTests
{
    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public AnalysisProcessServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task AssignAnalysis_saves_the_process_with_its_audit_row_and_increments_the_sample_version()
    {
        var (sampleId, requestedAnalysisId) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var technicianId = await _scenario.ActiveEmployee();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var versionBefore = await SampleVersion(sampleId);

        var processId = await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technicianId);

        await using var check = _db.NewContext();
        var process = await check.Set<AnalysisProcess>().AsNoTracking().SingleAsync(p => p.Id == processId);
        Assert.Equal((sampleId, requestedAnalysisId, technicianId, ProcessStatus.Assigned, true),
            (process.SampleId, process.RequestedAnalysisId, process.EmployeeId, process.Status, process.IsOpen));
        Assert.Equal(versionBefore + 1, await SampleVersion(sampleId));

        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .SingleAsync(e => e.Action == "AnalysisAssigned" && e.EntityId == processId);
        Assert.Equal(nameof(AnalysisProcess), audit.EntityType);
        Assert.Equal(managerId, audit.EmployeeId);
    }

    [Fact]
    public async Task Two_parallel_assignments_of_the_same_analysis_one_gets_ConflictException()
    {
        var (sampleId, requestedAnalysisId) = await _scenario.ReceivedSampleWithRequestedAnalysis();
        var first = await _scenario.ActiveEmployee();
        var second = await _scenario.ActiveEmployee();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);

        var serviceA = _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee);
        var serviceB = _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee);
        var outcomes = await Task.WhenAll(
            LabProcessingScenario.Capture(() => serviceA.AssignAnalysis(sampleId, requestedAnalysisId, first)),
            LabProcessingScenario.Capture(() => serviceB.AssignAnalysis(sampleId, requestedAnalysisId, second)));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConflictException);

        await using var check = _db.NewContext();
        Assert.Equal(1, await check.Set<AnalysisProcess>().CountAsync(p => p.RequestedAnalysisId == requestedAnalysisId));
        Assert.Equal(1, await check.Set<AuditEntry>().CountAsync(e =>
            e.Action == "AnalysisAssigned" && e.Details!.Contains($"requested analysis {requestedAnalysisId},")));
    }

    private async Task<int> SampleVersion(int sampleId)
    {
        await using var ctx = _db.NewContext();
        return (await ctx.Set<Sample>().AsNoTracking().SingleAsync(s => s.Id == sampleId)).Version;
    }
}
