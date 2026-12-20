using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.LabProcessing;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.Shared;

/// <summary>
/// The three foreign keys between the modules (Infrastructure.Shared.CrossModuleForeignKeys, DDD 0.5.3, 4.2) on a
/// real PostgreSQL: unknown references are refused as ConflictException, valid ones are saved, and a referenced
/// row cannot be deleted (Restrict).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class CrossModuleForeignKeyTests
{
    private const string SamplePatient = "fk_sample_patient_patient_id";
    private const string ProcessRequestedAnalysis = "fk_analysis_process_requested_analysis_requested_analysis_id";
    private const string ReportResultResult = "fk_report_results_result_result_id";

    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public CrossModuleForeignKeyTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_sample_of_an_unknown_patient_is_a_Conflict()
    {
        var collector = await TestEmployees.Create(_db);

        var error = await Assert.ThrowsAsync<ConflictException>(() => Save(NewSample(int.MaxValue, collector)));

        Assert.Contains(SamplePatient, error.Message);
    }

    [Fact]
    public async Task An_analysis_process_of_an_unknown_requested_analysis_is_a_Conflict()
    {
        var technician = await TestEmployees.Create(_db, EmployeeRole.Technician);
        var sampleId = await Save(NewSample(await TestReferences.Patient(_db), technician));

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            Save(AnalysisProcess.Assign(sampleId, int.MaxValue, technician)));

        Assert.Contains(ProcessRequestedAnalysis, error.Message);
    }

    [Fact]
    public async Task A_report_linking_an_unknown_result_is_a_Conflict()
    {
        var requestId = await TestPatientPortal.CreateRequest(_db);

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Report.CreateDraft(NewReportNumber(), requestId, [int.MaxValue])));

        Assert.Contains(ReportResultResult, error.Message);
    }

    [Fact]
    public async Task Valid_references_across_the_modules_are_saved()
    {
        var technician = await TestEmployees.Create(_db, EmployeeRole.Technician);
        var (patientId, requestedAnalyses) = await TestReferences.RequestedAnalyses(_db, 1);
        var requestId = await RequestOf(requestedAnalyses[0]);

        var sampleId = await Save(NewSample(patientId, technician));
        var process = AnalysisProcess.Assign(sampleId, requestedAnalyses[0], technician);
        process.Start(technician, Now.AddMinutes(-30));
        process.RecordResult(technician, "5.4", "mmol/L", "3.9-5.6", "Normal", Now);
        await Save(process);
        var reportId = await Save(Report.CreateDraft(NewReportNumber(), requestId, [process.Result!.Id]));

        await using var check = _db.NewContext();
        Assert.Equal(patientId, (await check.Set<Sample>().SingleAsync(s => s.Id == sampleId)).PatientId);
        Assert.Equal(requestedAnalyses[0], (await check.Set<AnalysisProcess>().SingleAsync(p => p.Id == process.Id)).RequestedAnalysisId);
        var report = await check.Set<Report>().Include("_resultLinks").SingleAsync(r => r.Id == reportId);
        Assert.Equal([process.Result.Id], report.ResultIds);
    }

    [Fact]
    public async Task A_patient_with_a_sample_cannot_be_deleted()
    {
        var patientId = await TestReferences.Patient(_db);
        await Save(NewSample(patientId, await TestEmployees.Create(_db)));

        var error = await DeleteFails($"DELETE FROM patient WHERE id = {patientId}");

        Assert.Equal(SamplePatient, error.ConstraintName);
    }

    [Fact]
    public async Task A_requested_analysis_with_a_process_cannot_be_deleted()
    {
        var technician = await TestEmployees.Create(_db, EmployeeRole.Technician);
        var (patientId, requestedAnalyses) = await TestReferences.RequestedAnalyses(_db, 1);
        var sampleId = await Save(NewSample(patientId, technician));
        await Save(AnalysisProcess.Assign(sampleId, requestedAnalyses[0], technician));

        var error = await DeleteFails($"DELETE FROM requested_analysis WHERE id = {requestedAnalyses[0]}");

        Assert.Equal(ProcessRequestedAnalysis, error.ConstraintName);
    }

    [Fact]
    public async Task A_result_in_a_report_cannot_be_deleted()
    {
        var resultId = (await TestReferences.Results(_db, 1))[0];
        await Save(Report.CreateDraft(NewReportNumber(), await TestPatientPortal.CreateRequest(_db), [resultId]));

        var error = await DeleteFails($"DELETE FROM result WHERE id = {resultId}");

        Assert.Equal(ReportResultResult, error.ConstraintName);
    }

    [Fact]
    public async Task The_three_foreign_keys_exist_in_the_database_with_ON_DELETE_RESTRICT()
    {
        await using var ctx = _db.NewContext();
        var connection = (NpgsqlConnection)ctx.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT c.conname, c.conrelid::regclass::text, a.attname, c.confrelid::regclass::text, c.confdeltype::text
            FROM pg_constraint c
            JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = c.conkey[1]
            WHERE c.contype = 'f' AND c.conname = ANY(@names)
            ORDER BY c.conname
            """, connection);
        command.Parameters.AddWithValue("names", new[] { SamplePatient, ProcessRequestedAnalysis, ReportResultResult });

        var found = new List<(string Name, string Table, string Column, string Target, string OnDelete)>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                found.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
            }
        }

        // confdeltype 'r' = RESTRICT.
        Assert.Equal(
            [
                (ProcessRequestedAnalysis, "analysis_process", "requested_analysis_id", "requested_analysis", "r"),
                (ReportResultResult, "report_results", "result_id", "result", "r"),
                (SamplePatient, "sample", "patient_id", "patient", "r")
            ],
            found);
    }

    /// <summary>A delete statement refused by a foreign key (23503); returns the Postgres error.</summary>
    private async Task<PostgresException> DeleteFails(FormattableString sql)
    {
        await using var ctx = _db.NewContext();
        var error = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(sql));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        return error;
    }

    private async Task<int> RequestOf(int requestedAnalysisId)
    {
        await using var ctx = _db.NewContext();
        return (await ctx.Set<AnalysisRequest>().Include(r => r.Items)
            .SingleAsync(r => r.Items.Any(i => i.Id == requestedAnalysisId))).Id;
    }

    private static Sample NewSample(int patientId, int collector) =>
        Sample.Collect(patientId, "Blood", Now.AddHours(-2), collector, "FK-" + Guid.NewGuid().ToString("N")[..16], Now);

    private static string NewReportNumber() => "RPT-" + Guid.NewGuid().ToString("N")[..12];

    private async Task<int> Save(Sample sample)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();
        return sample.Id;
    }

    private async Task<int> Save(AnalysisProcess process)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(process);
        await UnitOfWork(ctx).SaveChanges();
        return process.Id;
    }

    private async Task<int> Save(Report report)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(report);
        await UnitOfWork(ctx).SaveChanges();
        return report.Id;
    }
}
