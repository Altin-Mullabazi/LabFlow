using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

/// <summary>
/// Maps <see cref="AnalysisProcess"/> to <c>analysis_process</c>; the status is stored as text (enum → string
/// convention). <c>sample_id</c> and <c>employee_id</c> have foreign keys (same module); <c>requested_analysis_id</c>
/// is a plain domain reference to the Patient Portal module (only an int id); its foreign key to
/// <c>requested_analysis</c> is declared in Infrastructure.Shared.CrossModuleForeignKeys. At most one open process
/// per requested analysis (filtered unique index).
/// </summary>
public class AnalysisProcessConfiguration : IEntityTypeConfiguration<AnalysisProcess>
{
    public void Configure(EntityTypeBuilder<AnalysisProcess> b)
    {
        b.ToTable("analysis_process");
        b.HasKey(p => p.Id);
        b.Property(p => p.Status).HasMaxLength(20);
        b.Ignore(p => p.IsRunning);

        b.HasIndex(p => p.SampleId);
        b.HasIndex(p => p.RequestedAnalysisId).IsUnique().HasFilter("is_open = true");

        b.HasOne<Sample>()
            .WithMany()
            .HasForeignKey(p => p.SampleId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(p => p.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.Result)
            .WithOne()
            .HasForeignKey<Result>(r => r.AnalysisProcessId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// Maps <see cref="Result"/> to <c>result</c>. It is a child of <see cref="AnalysisProcess"/> (one result per
/// process, unique <c>analysis_process_id</c>), so changing only the result increments the process's Version.
/// Indexed by status for the validation queue.
/// </summary>
public class ResultConfiguration : IEntityTypeConfiguration<Result>
{
    public void Configure(EntityTypeBuilder<Result> b)
    {
        b.ToTable("result");
        b.HasKey(r => r.Id);
        b.Property(r => r.Value).HasMaxLength(Result.ValueMaxLength).IsRequired();
        b.Property(r => r.Unit).HasMaxLength(Result.UnitMaxLength);
        b.Property(r => r.NormalRange).HasMaxLength(Result.NormalRangeMaxLength);
        b.Property(r => r.Interpretation).HasMaxLength(Result.InterpretationMaxLength);
        b.Property(r => r.Status).HasMaxLength(20);

        b.HasIndex(r => r.Status);

        b.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(r => r.ValidatedByEmployeeId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasAggregateRoot<Result, AnalysisProcess>(r => r.AnalysisProcessId);
    }
}
