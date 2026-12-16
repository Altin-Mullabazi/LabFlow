using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

/// <summary>
/// Maps <see cref="Report"/> to <c>report</c> and its <see cref="ReportResult"/> links to <c>report_results</c>
/// (DDD 0.5.3). The links are a plain dependent entity reached only through the private field <c>_resultLinks</c>,
/// not an owned type, so <c>result_id</c> can later get a foreign key to <c>result</c>.
/// <c>request_id</c> has a foreign key to <c>analysis_request</c> (Restrict), so a request with reports cannot be
/// deleted. The foreign key from <c>result_id</c> to <c>result</c> is added when that table exists.
/// </summary>
public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    internal const string ResultLinksField = "_resultLinks";
    internal const string ReportIdColumn = "ReportId";

    public void Configure(EntityTypeBuilder<Report> b)
    {
        b.ToTable("report");
        b.HasKey(r => r.Id);
        b.Property(r => r.ReportNumber).HasMaxLength(50).IsRequired();
        b.Property(r => r.Status).HasMaxLength(20);
        b.Property(r => r.DocumentLocation).HasMaxLength(500);
        b.Ignore(r => r.ResultIds);

        b.HasIndex(r => r.ReportNumber).IsUnique();
        // At most one Issued report per request. Status is stored as text (enum → string convention).
        b.HasIndex(r => r.RequestId).IsUnique().HasFilter($"status = '{nameof(ReportStatus.Issued)}'");

        b.HasOne<AnalysisRequest>()
            .WithMany()
            .HasForeignKey(r => r.RequestId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasMany<ReportResult>(ResultLinksField)
            .WithOne()
            .HasForeignKey(ReportIdColumn)
            .OnDelete(DeleteBehavior.Cascade);
        b.Navigation(ResultLinksField).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class ReportResultConfiguration : IEntityTypeConfiguration<ReportResult>
{
    public void Configure(EntityTypeBuilder<ReportResult> b)
    {
        b.ToTable("report_results");
        b.Property<int>(ReportConfiguration.ReportIdColumn);
        b.HasKey(ReportConfiguration.ReportIdColumn, nameof(ReportResult.ResultId));
        b.Property(l => l.ResultId).ValueGeneratedNever();
    }
}
