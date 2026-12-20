using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.PatientPortal;

public sealed record CreateAnalysisTypeBody(string Code, string Name, string Description, string RequiredSampleType, int PlannedDuration);

public sealed record CreateAnalysisTypeResponse(int AnalysisTypeId);

/// <summary>Everything but the code, which never changes.</summary>
public sealed record UpdateAnalysisTypeBody(string Name, string Description, string RequiredSampleType, int PlannedDuration);

/// <summary>
/// The analysis type catalog for staff (M1). Any staff member gets past the policy; the allowed roles are checked by
/// <see cref="AnalysisTypeService"/>, and its exceptions are turned into HTTP responses by HttpExceptionHandler.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class AnalysisTypesController : ControllerBase
{
    private readonly AnalysisTypeService _types;

    public AnalysisTypesController(AnalysisTypeService types)
    {
        _types = types;
    }

    [HttpGet("api/analysis-types")]
    public async Task<ActionResult<IReadOnlyList<AnalysisTypeDetail>>> ListTypes() => Ok(await _types.ListTypes());

    [HttpPost("api/analysis-types")]
    public async Task<IActionResult> CreateType(CreateAnalysisTypeBody body)
    {
        var id = await _types.CreateType(body.Code, body.Name, body.Description, body.RequiredSampleType, body.PlannedDuration);
        return StatusCode(StatusCodes.Status201Created, new CreateAnalysisTypeResponse(id));
    }

    [HttpPut("api/analysis-types/{id:int}")]
    public async Task<IActionResult> UpdateType(int id, UpdateAnalysisTypeBody body)
    {
        await _types.UpdateType(id, body.Name, body.Description, body.RequiredSampleType, body.PlannedDuration);
        return NoContent();
    }
}
