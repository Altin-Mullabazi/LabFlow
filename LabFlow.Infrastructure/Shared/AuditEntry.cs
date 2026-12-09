using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// One row of the audit log (DDD 0.6): when, who (employee or patient), which action on which entity, and details.
/// Not a domain entity: it is written only by <see cref="AuditLog"/> and is never changed.
/// </summary>
public sealed class AuditEntry
{
    private AuditEntry() { }

    internal AuditEntry(
        DateTime occurredAt,
        int? employeeId,
        int? patientId,
        string action,
        string entityType,
        int? entityId,
        string? details)
    {
        OccurredAt = occurredAt;
        EmployeeId = employeeId;
        PatientId = patientId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Details = details;
    }

    public long Id { get; private set; }

    public DateTime OccurredAt { get; private set; }

    public int? EmployeeId { get; private set; }

    public int? PatientId { get; private set; }

    public string Action { get; private set; } = null!;

    public string EntityType { get; private set; } = null!;

    public int? EntityId { get; private set; }

    public string? Details { get; private set; }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public const int ActionMaxLength = 100;
    public const int EntityTypeMaxLength = 100;
    public const int DetailsMaxLength = 2000;

    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("audit_entries");
        b.HasKey(e => e.Id);
        b.Property(e => e.OccurredAt).IsRequired();
        b.Property(e => e.Action).HasMaxLength(ActionMaxLength).IsRequired();
        b.Property(e => e.EntityType).HasMaxLength(EntityTypeMaxLength).IsRequired();
        b.Property(e => e.Details).HasMaxLength(DetailsMaxLength);
        b.HasIndex(e => new { e.EntityType, e.EntityId });
        b.HasIndex(e => e.OccurredAt);
    }
}
