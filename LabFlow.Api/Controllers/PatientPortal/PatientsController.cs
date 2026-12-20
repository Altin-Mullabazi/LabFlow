using System.Text.Json.Serialization;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Domain.PatientPortal.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.PatientPortal;

/// <summary>Gender is read from its name (Female, Male, Other).</summary>
public sealed record RegisterPatientBody(
    string PersonalNumber,
    string FirstName,
    string LastName,
    DateOnly DateOfBirth,
    [property: JsonConverter(typeof(JsonStringEnumConverter<Gender>))] Gender Gender,
    string Phone,
    string? Address);

public sealed record RegisterPatientResponse(int PatientId);

/// <summary>The personal number goes in the body, so it does not end up in URLs and access logs.</summary>
public sealed record FindPatientBody(string PersonalNumber);

public sealed record ChangePhoneBody(string Phone);

public sealed record ConfirmPhoneBody(string Code);

/// <summary>
/// Patients for laboratory staff (M1). Any staff member gets past the policy; the allowed roles are checked by
/// <see cref="PatientService"/>, and its exceptions are turned into HTTP responses by HttpExceptionHandler.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class PatientsController : ControllerBase
{
    private readonly PatientService _patients;

    public PatientsController(PatientService patients)
    {
        _patients = patients;
    }

    [HttpPost("api/patients")]
    public async Task<IActionResult> RegisterPatient(RegisterPatientBody body)
    {
        var id = await _patients.RegisterPatient(body.PersonalNumber, body.FirstName, body.LastName, body.DateOfBirth,
            body.Gender, body.Phone, body.Address ?? "");
        return StatusCode(StatusCodes.Status201Created, new RegisterPatientResponse(id));
    }

    [HttpPost("api/patients/search")]
    public async Task<ActionResult<PatientInfo>> FindPatient(FindPatientBody body) =>
        Ok(await _patients.FindPatient(body.PersonalNumber));

    [HttpPut("api/patients/{id:int}/phone")]
    public async Task<IActionResult> ChangePatientPhone(int id, ChangePhoneBody body)
    {
        await _patients.ChangePatientPhone(id, body.Phone);
        return NoContent();
    }

    [HttpPost("api/patients/{id:int}/phone-code")]
    public async Task<IActionResult> SendPhoneCode(int id)
    {
        await _patients.SendPhoneCode(id);
        return NoContent();
    }

    [HttpPost("api/patients/{id:int}/phone-confirmation")]
    public async Task<IActionResult> ConfirmPhone(int id, ConfirmPhoneBody body)
    {
        await _patients.ConfirmPhone(id, body.Code);
        return NoContent();
    }
}
