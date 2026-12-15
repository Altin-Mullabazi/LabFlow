using LabFlow.Domain.PatientPortal.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

/// <summary>Maps <see cref="AnalysisType"/> to <c>analysis_type</c>, with a unique <c>code</c>.</summary>
public class AnalysisTypeConfiguration : IEntityTypeConfiguration<AnalysisType>
{
    public void Configure(EntityTypeBuilder<AnalysisType> b)
    {
        b.ToTable("analysis_type");
        b.HasKey(t => t.Id);
        b.Property(t => t.Code).HasMaxLength(AnalysisType.CodeMaxLength).IsRequired();
        b.Property(t => t.Name).HasMaxLength(AnalysisType.NameMaxLength).IsRequired();
        b.Property(t => t.Description).IsRequired();
        b.Property(t => t.RequiredSampleType).HasMaxLength(AnalysisType.RequiredSampleTypeMaxLength).IsRequired();

        b.HasIndex(t => t.Code).IsUnique();
    }
}
