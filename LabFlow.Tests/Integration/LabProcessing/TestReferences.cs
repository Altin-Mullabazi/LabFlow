using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.PatientPortal;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>
/// Real rows for the cross-module foreign keys (sample → patient, analysis process → requested analysis,
/// report result → result), for tests that only need a valid reference.
/// </summary>
public static class TestReferences
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    public static Task<int> Patient(PostgreSqlFixture db) => TestPatientPortal.CreatePatient(db);

    /// <summary>A real request with <paramref name="count"/> Routine analyses (each of a new type), ids ascending.</summary>
    public static async Task<(int PatientId, IReadOnlyList<int> RequestedAnalysisIds)> RequestedAnalyses(
        PostgreSqlFixture db, int count, int? patientId = null)
    {
        var patient = patientId ?? await TestPatientPortal.CreatePatient(db);
        var items = new List<(int, Priority)>();
        for (var i = 0; i < count; i++)
        {
            items.Add((await TestPatientPortal.CreateAnalysisType(db), Priority.Routine));
        }

        await using var ctx = db.NewContext();
        var request = AnalysisRequest.Create(patient, TestPatientPortal.RequestedAt, "", items);
        ctx.Add(request);
        await UnitOfWork(ctx).SaveChanges();
        return (patient, request.Items.Select(i => i.Id).Order().ToList());
    }

    public static async Task<int> RequestedAnalysis(PostgreSqlFixture db) => (await RequestedAnalyses(db, 1)).RequestedAnalysisIds[0];

    /// <summary>
    /// <paramref name="count"/> real entered results of one sample, ids ascending: a technician, a patient with a
    /// request, a Blood sample and one completed process per requested analysis.
    /// </summary>
    public static async Task<IReadOnlyList<int>> Results(PostgreSqlFixture db, int count)
    {
        var technician = await TestEmployees.Create(db, EmployeeRole.Technician);
        var (patientId, requestedAnalyses) = await RequestedAnalyses(db, count);

        await using var ctx = db.NewContext();
        var sample = Sample.Collect(patientId, "Blood", Now.AddHours(-2), technician,
            "BC-" + Guid.NewGuid().ToString("N")[..16], Now);
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();

        var processes = requestedAnalyses.Select(ra =>
        {
            var process = AnalysisProcess.Assign(sample.Id, ra, technician);
            process.Start(technician, Now.AddMinutes(-30));
            process.RecordResult(technician, "5.4", "mmol/L", "3.9-5.6", "Normal", Now);
            return process;
        }).ToList();
        ctx.AddRange(processes);
        await UnitOfWork(ctx).SaveChanges();
        return processes.Select(p => p.Result!.Id).Order().ToList();
    }
}
