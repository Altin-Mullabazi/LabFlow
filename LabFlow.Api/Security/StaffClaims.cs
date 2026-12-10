namespace LabFlow.Api.Security;

/// <summary>
/// Claims of the staff principal. Only <see cref="Subject"/> comes from the token; <see cref="Kind"/>,
/// <see cref="Role"/> and <see cref="Permission"/> are added on every request from the current account state.
/// </summary>
public static class StaffClaims
{
    public const string Subject = "sub";
    public const string Kind = "labflow:kind";
    public const string Role = "labflow:role";
    public const string Permission = "labflow:permission";

    public const string StaffKind = "Staff";
}
