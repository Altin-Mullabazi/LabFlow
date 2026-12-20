using System.Text.Json.Serialization;
using LabFlow.Api.Security;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Domain.LabProcessing.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.LabProcessing;

/// <summary>A new employee; the role is given by name ("Technician") or number.</summary>
public sealed record CreateEmployeeBody(
    string PersonalNumber,
    string FullName,
    string Email,
    [property: JsonConverter(typeof(JsonStringEnumConverter<EmployeeRole>))] EmployeeRole Role,
    string? Specialization);

/// <summary>Carries the temporary password, shown only once: the response is sent with Cache-Control: no-store.</summary>
public sealed record CreateEmployeeResponse(int EmployeeId, string TemporaryPassword);

public sealed record UpdateEmployeeBody(string FullName, string Email, string? Specialization);

public sealed record ChangeRoleBody(
    [property: JsonConverter(typeof(JsonStringEnumConverter<EmployeeRole>))] EmployeeRole Role);

public sealed record SetPermissionBody(string Permission, bool Granted);

/// <summary>
/// Staff administration (M2). Any staff member gets past the policy; <see cref="EmployeeService"/> checks the role
/// (administrators only, except api/employees/me for every staff role and api/employees/technicians for LabEmployee
/// and Administrator), and its exceptions are turned into HTTP responses by HttpExceptionHandler.
/// The worklist of an employee (api/employees/{employeeId}/worklist) is served by AnalysisProcessesController.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class EmployeesController : ControllerBase
{
    private readonly EmployeeService _employees;

    public EmployeesController(EmployeeService employees)
    {
        _employees = employees;
    }

    [HttpPost("api/employees")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> CreateEmployee(CreateEmployeeBody body)
    {
        var created = await _employees.CreateEmployee(
            body.PersonalNumber, body.FullName, body.Email, body.Role, body.Specialization);
        return Created($"/api/employees/{created.EmployeeId}",
            new CreateEmployeeResponse(created.EmployeeId, created.TemporaryPassword));
    }

    [HttpGet("api/employees")]
    public async Task<ActionResult<IReadOnlyList<EmployeeDetail>>> ListEmployees() =>
        Ok(await _employees.ListEmployees());

    /// <summary>The caller's own profile; "me" never matches {id:int}.</summary>
    [HttpGet("api/employees/me")]
    public async Task<ActionResult<MyProfile>> GetMyProfile() =>
        Ok(await _employees.GetMyProfile());

    [HttpGet("api/employees/technicians")]
    public async Task<ActionResult<IReadOnlyList<TechnicianItem>>> ListActiveTechnicians() =>
        Ok(await _employees.ListActiveTechnicians());

    [HttpGet("api/employees/{id:int}")]
    public async Task<ActionResult<EmployeeDetail>> GetEmployee(int id) =>
        Ok(await _employees.GetEmployee(id));

    [HttpPut("api/employees/{id:int}")]
    public async Task<IActionResult> UpdateEmployee(int id, UpdateEmployeeBody body)
    {
        await _employees.UpdateEmployee(id, body.FullName, body.Email, body.Specialization);
        return NoContent();
    }

    [HttpPost("api/employees/{id:int}/role")]
    public async Task<IActionResult> ChangeRole(int id, ChangeRoleBody body)
    {
        await _employees.ChangeRole(id, body.Role);
        return NoContent();
    }

    [HttpPost("api/employees/{id:int}/permissions")]
    public async Task<IActionResult> SetPermission(int id, SetPermissionBody body)
    {
        await _employees.SetPermission(id, body.Permission, body.Granted);
        return NoContent();
    }

    [HttpPost("api/employees/{id:int}/deactivate")]
    public async Task<IActionResult> DeactivateEmployee(int id)
    {
        await _employees.DeactivateEmployee(id);
        return NoContent();
    }

    [HttpPost("api/employees/{id:int}/activate")]
    public async Task<IActionResult> ActivateEmployee(int id)
    {
        await _employees.ActivateEmployee(id);
        return NoContent();
    }
}
