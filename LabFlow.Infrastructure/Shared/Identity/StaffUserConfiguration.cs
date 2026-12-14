using LabFlow.Domain.LabProcessing.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.Shared.Identity;

/// <summary>Identity tables in snake_case, applied after the Identity base model.</summary>
public class StaffUserConfiguration : IEntityTypeConfiguration<StaffUser>
{
    public void Configure(EntityTypeBuilder<StaffUser> b)
    {
        b.ToTable("staff_users");
        b.HasIndex(u => u.EmployeeId).IsUnique();
        // One login account per employee. Restrict: an employee with an account cannot be deleted.
        b.HasOne<Employee>()
            .WithOne()
            .HasForeignKey<StaffUser>(u => u.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(u => u.NormalizedUserName).IsUnique().HasDatabaseName("ix_staff_users_normalized_user_name");
        b.HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName("ix_staff_users_normalized_email");
    }
}

public class StaffUserClaimConfiguration : IEntityTypeConfiguration<IdentityUserClaim<int>>
{
    public void Configure(EntityTypeBuilder<IdentityUserClaim<int>> b) => b.ToTable("staff_user_claims");
}

public class StaffUserLoginConfiguration : IEntityTypeConfiguration<IdentityUserLogin<int>>
{
    public void Configure(EntityTypeBuilder<IdentityUserLogin<int>> b) => b.ToTable("staff_user_logins");
}

public class StaffUserTokenConfiguration : IEntityTypeConfiguration<IdentityUserToken<int>>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<int>> b) => b.ToTable("staff_user_tokens");
}
