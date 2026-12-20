using LabFlow.Domain.LabProcessing.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

/// <summary>
/// Maps <see cref="Sample"/> to <c>sample</c>; the status is stored as text (enum → string convention).
/// <c>patient_id</c> is a plain domain reference to the Patient Portal module (only an int id); its foreign key to
/// <c>patient</c> is declared in Infrastructure.Shared.CrossModuleForeignKeys. <c>collected_by_employee_id</c> has a foreign key to <c>employee</c>, since both belong to Lab Processing.
/// </summary>
public class SampleConfiguration : IEntityTypeConfiguration<Sample>
{
    public void Configure(EntityTypeBuilder<Sample> b)
    {
        b.ToTable("sample");
        b.HasKey(s => s.Id);
        b.Property(s => s.SampleType).HasMaxLength(Sample.SampleTypeMaxLength).IsRequired();
        b.Property(s => s.Barcode).HasMaxLength(Sample.BarcodeMaxLength).IsRequired();
        b.Property(s => s.Status).HasMaxLength(20);

        b.HasIndex(s => s.Barcode).IsUnique();
        b.HasIndex(s => s.PatientId);

        b.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(s => s.CollectedByEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
