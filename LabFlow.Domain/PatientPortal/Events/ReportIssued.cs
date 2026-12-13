using LabFlow.Domain.Shared;

namespace LabFlow.Domain.PatientPortal.Events;

/// <summary>
/// A report was issued. Carries the report number, not the id: the report is created and issued in the
/// same operation, before the database assigns its id (DDD 0.3).
/// </summary>
public sealed record ReportIssued(string ReportNumber, int RequestId, DateTime OccurredAt) : IDomainEvent;
