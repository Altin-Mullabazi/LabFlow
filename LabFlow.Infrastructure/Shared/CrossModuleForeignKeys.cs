using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.PatientPortal.Entities;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// The foreign keys between the two modules (DDD 0.5.3, 4.2). In the domain these are plain references (only an int
/// id, no navigation property), so neither module's entities depend on the other's; the database still guarantees
/// that the referenced row exists. Declared here because only Infrastructure.Shared may reference both modules (M8).
/// All are Restrict: a referenced patient, requested analysis or result cannot be deleted. The services keep their
/// own checks (IPatientQuery, IRequestedAnalysisQuery, ...) for clear 404/409 answers; a violation that gets past
/// them (23503) becomes a ConflictException in EfUnitOfWork. Constraint names come from the snake_case convention.
/// </summary>
public static class CrossModuleForeignKeys
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        // #4 sample.patient_id → patient
        modelBuilder.Entity<Sample>()
            .HasOne<Patient>()
            .WithMany()
            .HasForeignKey(s => s.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        // #6 analysis_process.requested_analysis_id → requested_analysis
        modelBuilder.Entity<AnalysisProcess>()
            .HasOne<RequestedAnalysis>()
            .WithMany()
            .HasForeignKey(p => p.RequestedAnalysisId)
            .OnDelete(DeleteBehavior.Restrict);

        // #11 report_results.result_id → result
        modelBuilder.Entity<ReportResult>()
            .HasOne<Result>()
            .WithMany()
            .HasForeignKey(l => l.ResultId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
