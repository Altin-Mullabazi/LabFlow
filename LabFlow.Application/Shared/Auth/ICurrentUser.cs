namespace LabFlow.Application.Shared.Auth;

public enum UserKind
{
    Patient,
    Staff
}

/// <summary>The authenticated caller of the current request.</summary>
public interface ICurrentUser
{
    UserKind Kind { get; }

    int? PatientId { get; }

    int? EmployeeId { get; }

    string? Role { get; }

    bool HasPermission(string name);
}
