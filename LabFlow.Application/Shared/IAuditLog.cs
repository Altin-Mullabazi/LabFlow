namespace LabFlow.Application.Shared;

/// <summary>Records who did what to which entity.</summary>
public interface IAuditLog
{
    void Record(string action, string entityType, int? entityId, string? details = null);
}
