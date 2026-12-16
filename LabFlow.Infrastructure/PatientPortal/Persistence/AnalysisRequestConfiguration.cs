using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

/// <summary>
/// Maps <see cref="AnalysisRequest"/> to <c>analysis_request</c> and its <see cref="RequestedAnalysis"/> items to
/// <c>requested_analysis</c>. The items are a plain dependent entity (not an owned type) reached through the
/// private field <c>_items</c> and deleted with the request. <c>patient_id</c> has a foreign key to <c>patient</c>
/// (same module); statuses and priority are stored as text (enum → string convention).
/// </summary>
public class AnalysisRequestConfiguration : IEntityTypeConfiguration<AnalysisRequest>
{
    public void Configure(EntityTypeBuilder<AnalysisRequest> b)
    {
        b.ToTable("analysis_request");
        b.HasKey(r => r.Id);
        b.Property(r => r.Status).HasMaxLength(20);
        b.Property(r => r.ClinicalNotes).IsRequired();
        b.Ignore(r => r.ActiveItemIds);

        b.HasIndex(r => r.PatientId);

        b.HasOne<Patient>()
            .WithMany()
            .HasForeignKey(r => r.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(i => i.AnalysisRequestId)
            .OnDelete(DeleteBehavior.Cascade);
        b.Navigation(r => r.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>
/// Maps <see cref="RequestedAnalysis"/> to <c>requested_analysis</c>. It is a child of <see cref="AnalysisRequest"/>,
/// so changing only an item increments the request's Version. <c>analysis_type_id</c> has a foreign key to
/// <c>analysis_type</c>, so a type in use cannot be deleted.
/// </summary>
public class RequestedAnalysisConfiguration : IEntityTypeConfiguration<RequestedAnalysis>
{
    public void Configure(EntityTypeBuilder<RequestedAnalysis> b)
    {
        b.ToTable("requested_analysis");
        b.HasKey(i => i.Id);
        b.Property(i => i.Priority).HasMaxLength(20);
        b.Property(i => i.Status).HasMaxLength(20);
        b.Ignore(i => i.IsActive);
        b.Ignore(i => i.IsFinal);

        b.HasOne<AnalysisType>()
            .WithMany()
            .HasForeignKey(i => i.AnalysisTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasAggregateRoot<RequestedAnalysis, AnalysisRequest>(i => i.AnalysisRequestId);
    }
}
