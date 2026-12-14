using LabFlow.Domain.LabProcessing.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.LabProcessing.Persistence;

/// <summary>Maps <see cref="Employee"/> to <c>employee</c>; the role is stored as text (enum → string convention).</summary>
public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.ToTable("employee");
        b.HasKey(e => e.Id);
        b.Property(e => e.PersonalNumber).HasMaxLength(Employee.PersonalNumberMaxLength).IsRequired();
        b.Property(e => e.FullName).HasMaxLength(Employee.FullNameMaxLength).IsRequired();
        b.Property(e => e.Email).HasMaxLength(Employee.EmailMaxLength).IsRequired();
        b.Property(e => e.Role).HasMaxLength(20);
        b.Property(e => e.Specialization).HasMaxLength(Employee.SpecializationMaxLength);

        b.HasIndex(e => e.PersonalNumber).IsUnique();
        b.HasIndex(e => e.Email).IsUnique();
    }
}
