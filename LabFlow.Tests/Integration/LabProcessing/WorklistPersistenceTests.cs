using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>AnalysisProcessService.GetWorklist with the real services and real Patient Portal data on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class WorklistPersistenceTests
{
    private readonly PostgreSqlFixture _db;
    private readonly LabProcessingScenario _scenario;

    public WorklistPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        _scenario = new LabProcessingScenario(db, new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task The_worklist_follows_priority_start_result_and_cancellation_in_the_Patient_Portal()
    {
        var (requestId, sampleId, routineAnalysis, urgentAnalysis) = await RequestWithRoutineAndUrgentAnalysis();
        var (routineCode, urgentCode) = (await TypeCodeOf(routineAnalysis), await TypeCodeOf(urgentAnalysis));
        var technician = await _scenario.ActiveEmployee();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var assign = _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee);

        // The routine analysis is assigned first, so its process id is lower.
        var routineProcess = await assign.AssignAnalysis(sampleId, routineAnalysis, technician);
        var urgentProcess = await assign.AssignAnalysis(sampleId, urgentAnalysis, technician);

        Assert.Equal(
            [
                new(urgentProcess, sampleId, urgentAnalysis, "Assigned", "Urgent", urgentCode, "Complete blood count"),
                new(routineProcess, sampleId, routineAnalysis, "Assigned", "Routine", routineCode, "Complete blood count")
            ],
            await Worklist(technician));

        await _scenario.Service<AnalysisProcessService>(technician, Roles.Technician).StartProcess(routineProcess);
        Assert.Equal([("Assigned", urgentProcess), ("Processing", routineProcess)],
            (await Worklist(technician)).Select(i => (i.Status, i.ProcessId)));

        await _scenario.Service<AnalysisProcessService>(technician, Roles.Technician).StartProcess(urgentProcess);
        await _scenario.Service<ResultService>(technician, Roles.Technician).RecordResult(urgentProcess, "7.1", "", "", "");
        Assert.Equal([routineProcess], (await Worklist(technician)).Select(i => i.ProcessId));

        await CancelRequestInPatientPortal(requestId);
        Assert.Empty(await Worklist(technician));

        // A lab employee sees the same list for the technician.
        Assert.Empty(await _scenario.Service<AnalysisProcessService>(managerId, Roles.LabEmployee).GetWorklist(technician, 1, 10));
    }

    private Task<IReadOnlyList<WorklistItem>> Worklist(int technician) =>
        _scenario.Service<AnalysisProcessService>(technician, Roles.Technician).GetWorklist(technician, 1, 10);

    /// <summary>A real request with a Routine and an Urgent Blood analysis, and a received Blood sample of the patient.</summary>
    private async Task<(int RequestId, int SampleId, int RoutineAnalysis, int UrgentAnalysis)> RequestWithRoutineAndUrgentAnalysis()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var routineType = await TestPatientPortal.CreateAnalysisType(_db);
        var urgentType = await TestPatientPortal.CreateAnalysisType(_db);
        var collector = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);

        await using var ctx = _db.NewContext();
        var request = AnalysisRequest.Create(patientId, TestPatientPortal.RequestedAt, "",
            [(routineType, Priority.Routine), (urgentType, Priority.Urgent)]);
        var sample = Sample.Collect(patientId, "Blood", _scenario.Now.AddHours(-2), collector,
            "S-T-" + Guid.NewGuid().ToString("N")[..16], _scenario.Now.AddHours(-2));
        sample.Receive(_scenario.Now.AddHours(-1));
        ctx.Add(request);
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();

        return (request.Id, sample.Id,
            request.Items.Single(i => i.AnalysisTypeId == routineType).Id,
            request.Items.Single(i => i.AnalysisTypeId == urgentType).Id);
    }

    /// <summary>The code of the analysis type of a requested analysis, read straight from the database.</summary>
    private async Task<string> TypeCodeOf(int requestedAnalysisId)
    {
        await using var ctx = _db.NewContext();
        var typeId = await ctx.Set<AnalysisRequest>()
            .SelectMany(r => r.Items)
            .Where(i => i.Id == requestedAnalysisId)
            .Select(i => i.AnalysisTypeId)
            .SingleAsync();
        return await ctx.Set<AnalysisType>().Where(t => t.Id == typeId).Select(t => t.Code).SingleAsync();
    }

    private async Task CancelRequestInPatientPortal(int requestId)
    {
        await using var ctx = _db.NewContext();
        var request = await ctx.Set<AnalysisRequest>().Include(r => r.Items).SingleAsync(r => r.Id == requestId);
        request.Cancel();
        await UnitOfWork(ctx).SaveChanges();
    }
}
