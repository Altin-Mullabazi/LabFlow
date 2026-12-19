using LabFlow.Application.PatientPortal.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.PatientPortal.Persistence;

/// <summary>
/// Maps <see cref="OtpChallenge"/> to <c>otp_challenge</c> (DDD 1.7). Not an aggregate root: no version column, and
/// <see cref="Otp.OtpStore"/> changes rows with single statements, not through the unit of work. The index serves
/// "newest challenge" and "requests in the last hour" for a subject.
/// </summary>
public class OtpChallengeConfiguration : IEntityTypeConfiguration<OtpChallenge>
{
    public void Configure(EntityTypeBuilder<OtpChallenge> b)
    {
        b.ToTable("otp_challenge");
        b.HasKey(c => c.Id);
        b.Property(c => c.Purpose).HasMaxLength(30);
        b.Property(c => c.Subject).HasMaxLength(OtpChallenge.SubjectMaxLength).IsRequired();
        b.Property(c => c.Hash).HasMaxLength(100).IsRequired();
        b.Property(c => c.Salt).HasMaxLength(100).IsRequired();

        b.HasIndex(c => new { c.Purpose, c.Subject, c.CreatedAt });
    }
}
