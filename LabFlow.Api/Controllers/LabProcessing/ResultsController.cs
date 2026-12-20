using LabFlow.Api.Security;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.LabProcessing;

/// <summary>
/// Validation of results by laboratory staff (M2). Any staff member gets past the policy; the allowed roles are
/// checked by <see cref="ResultService"/>, and its exceptions are turned into HTTP responses by HttpExceptionHandler.
/// Results are recorded through AnalysisProcessesController.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class ResultsController : ControllerBase
{
    private readonly ResultService _results;

    public ResultsController(ResultService results)
    {
        _results = results;
    }

    [HttpPost("api/results/{id:int}/validate")]
    public async Task<IActionResult> ValidateResult(int id)
    {
        await _results.ValidateResult(id);
        return NoContent();
    }

    [HttpPost("api/results/{id:int}/reject")]
    public async Task<IActionResult> RejectResult(int id)
    {
        await _results.RejectResult(id);
        return NoContent();
    }

    [HttpGet("api/results/pending-validation")]
    public async Task<ActionResult<IReadOnlyList<PendingResultItem>>> GetPendingValidation(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Ok(await _results.GetPendingValidation(page, pageSize));
}
