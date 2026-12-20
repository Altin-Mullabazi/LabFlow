using System.Security.Claims;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.Shared.Auth;

namespace LabFlow.Api.Security;

/// <summary>
/// <see cref="ICurrentUser"/> from the principal of the current request. For staff, role and permissions were
/// loaded from the account on this request by <see cref="StaffAccountLoader"/>, not taken from the token. A patient
/// (token of the <see cref="PatientSecurity.Scheme"/> scheme) has only an id: no employee id, role or permission.
/// Without a request (event handlers, background work) or without login, the ids are null and no permission is held.
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public CurrentUser(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    private bool IsStaff =>
        Principal?.Identity?.IsAuthenticated == true && Principal.HasClaim(StaffClaims.Kind, StaffClaims.StaffKind);

    // A patient token carries its kind; a staff principal never does (the kind Staff is added by the loader).
    private bool IsPatient =>
        !IsStaff
        && Principal?.Identity?.IsAuthenticated == true
        && Principal.HasClaim(PatientTokenDefaults.KindClaim, PatientTokenDefaults.Kind);

    public UserKind Kind => IsStaff ? UserKind.Staff
        : IsPatient ? UserKind.Patient
        : throw new InvalidOperationException("There is no authenticated user in this request.");

    public int? PatientId =>
        IsPatient && int.TryParse(Principal!.FindFirst(StaffClaims.Subject)?.Value, out var id) ? id : null;

    public int? EmployeeId =>
        IsStaff && int.TryParse(Principal!.FindFirst(StaffClaims.Subject)?.Value, out var id) ? id : null;

    public string? Role => IsStaff ? Principal!.FindFirst(StaffClaims.Role)?.Value : null;

    public bool HasPermission(string name) => IsStaff && Principal!.HasClaim(StaffClaims.Permission, name);
}
