using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// Adds the audit row to the same <see cref="LabFlowDbContext"/> as the change, without saving it.
/// The next <see cref="IUnitOfWork.SaveChanges"/> stores the change and its audit row together, or neither (DDD 0.6).
/// </summary>
public sealed class AuditLog : IAuditLog
{
    private readonly LabFlowDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser? _currentUser;

    /// <param name="currentUser">
    /// Null where there is no authenticated caller (anonymous OTP login, event handlers):
    /// the row is then stored without employee and patient.
    /// </param>
    public AuditLog(LabFlowDbContext db, IClock clock, ICurrentUser? currentUser = null)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public void Record(string action, string entityType, int? entityId, string? details = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(action.Length, AuditEntryConfiguration.ActionMaxLength, nameof(action));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entityType.Length, AuditEntryConfiguration.EntityTypeMaxLength, nameof(entityType));
        if (details is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(details.Length, AuditEntryConfiguration.DetailsMaxLength, nameof(details));
        }

        _db.Set<AuditEntry>().Add(new AuditEntry(
            _clock.UtcNow,
            _currentUser?.EmployeeId,
            _currentUser?.PatientId,
            action,
            entityType,
            entityId,
            details));
    }
}
