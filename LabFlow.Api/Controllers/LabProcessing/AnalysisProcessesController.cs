using LabFlow.Api.Security;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.LabProcessing;

public sealed record AssignAnalysisBody(int SampleId, int RequestedAnalysisId, int EmployeeId);

public sealed record AssignAnalysisResponse(int ProcessId);

public sealed record RecordResultBody(string Value, string? Unit, string? NormalRange, string? Interpretation);

public sealed record RecordResultResponse(int ResultId);

/// <summary>
/// Analysis processes and worklists for laboratory staff (M2). The worklist route is here, not in an employees
/// controller, because it is served by <see cref="AnalysisProcessService"/>. Roles are checked by the services;
/// their exceptions are turned into HTTP responses by HttpExceptionHandler.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class AnalysisProcessesController : ControllerBase
{
    private readonly AnalysisProcessService _processes;
    private readonly ResultService _results;

    public AnalysisProcessesController(AnalysisProcessService processes, ResultService results)
    {
        _processes = processes;
        _results = results;
    }

    /// <summary>Assigns an analysis; there is no GET for a single process yet, so Location is the process path.</summary>
    [HttpPost("api/analysis-processes")]
    public async Task<IActionResult> AssignAnalysis(AssignAnalysisBody body)
    {
        var processId = await _processes.AssignAnalysis(body.SampleId, body.RequestedAnalysisId, body.EmployeeId);
        return Created($"/api/analysis-processes/{processId}", new AssignAnalysisResponse(processId));
    }

    [HttpPost("api/analysis-processes/{id:int}/start")]
    public async Task<IActionResult> StartProcess(int id)
    {
        await _processes.StartProcess(id);
        return NoContent();
    }

    [HttpPost("api/analysis-processes/{id:int}/cancel")]
    public async Task<IActionResult> CancelProcess(int id)
    {
        await _processes.CancelProcess(id);
        return NoContent();
    }

    [HttpPost("api/analysis-processes/{id:int}/result")]
    public async Task<IActionResult> RecordResult(int id, RecordResultBody body)
    {
        var resultId = await _results.RecordResult(id, body.Value, body.Unit, body.NormalRange, body.Interpretation);
        return Created($"/api/analysis-processes/{id}/result", new RecordResultResponse(resultId));
    }

    [HttpGet("api/employees/{employeeId:int}/worklist")]
    public async Task<ActionResult<IReadOnlyList<WorklistItem>>> GetWorklist(
        int employeeId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Ok(await _processes.GetWorklist(employeeId, page, pageSize));
}
