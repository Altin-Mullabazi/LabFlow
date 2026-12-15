using LabFlow.Domain.PatientPortal.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

/// <summary>
/// Maps <see cref="Patient"/> to <c>patient</c>. The <c>PhoneNumber</c> value object is owned and stored in the
/// required column <c>phone</c>; gender is stored as text (enum → string convention).
/// </summary>
public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> b)
    {
        b.ToTable("patient");
        b.HasKey(p => p.Id);
        b.Property(p => p.PersonalNumber).HasMaxLength(Patient.PersonalNumberMaxLength).IsRequired();
        b.Property(p => p.FirstName).HasMaxLength(Patient.FirstNameMaxLength).IsRequired();
        b.Property(p => p.LastName).HasMaxLength(Patient.LastNameMaxLength).IsRequired();
        b.Property(p => p.Gender).HasMaxLength(20);
        b.Property(p => p.Address).IsRequired();
        b.Ignore(p => p.IsPhoneVerified);

        b.OwnsOne(p => p.Phone, phone =>
        {
            // E.164: '+' and at most 15 digits.
            phone.Property(n => n.Value).HasColumnName("phone").HasMaxLength(16).IsRequired();
        });
        b.Navigation(p => p.Phone).IsRequired();

        b.HasIndex(p => p.PersonalNumber).IsUnique();
    }
}
