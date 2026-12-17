namespace LabFlow.Application.PatientPortal.Queries;

/// <summary>
/// What other modules may know about a patient. It has no phone and no address; <see cref="Gender"/> is the
/// name of the Patient Portal gender value, so readers do not depend on its domain enum.
/// </summary>
public sealed record PatientInfo(
    int PatientId,
    string PersonalNumber,
    string FirstName,
    string LastName,
    DateOnly DateOfBirth,
    string Gender);
