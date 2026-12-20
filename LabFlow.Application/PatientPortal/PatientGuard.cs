using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;

namespace LabFlow.Application.PatientPortal;

/// <summary>Check for patient portal operations: the caller must be a logged-in patient. Staff are refused too.</summary>
internal static class PatientGuard
{
    /// <returns>The caller's patient id.</returns>
    public static int Require(ICurrentUser user)
    {
        UserKind kind;
        try
        {
            kind = user.Kind;
        }
        catch (InvalidOperationException)
        {
            throw Forbidden();
        }

        return kind == UserKind.Patient && user.PatientId is int patientId ? patientId : throw Forbidden();
    }

    private static ForbiddenException Forbidden() => new("This operation is only for a logged-in patient.");
}
