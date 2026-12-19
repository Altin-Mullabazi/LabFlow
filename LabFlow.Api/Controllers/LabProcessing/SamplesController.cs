using LabFlow.Api.Security;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.LabProcessing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.LabProcessing;

/// <summary>A collected sample to register; <see cref="CollectionDate"/> is ISO 8601 (a value without zone is UTC).</summary>
public sealed record RegisterSampleBody(int PatientId, string SampleType, DateTime CollectionDate);

public sealed record RegisterSampleResponse(int SampleId);

/// <summary>
/// Samples for laboratory staff (M2). Any staff member gets past the policy; the allowed roles are checked by
/// <see cref="SampleService"/> and <see cref="AnalysisProcessService"/>, and their exceptions are turned into HTTP
/// responses by HttpExceptionHandler.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class SamplesController : ControllerBase
{
    private readonly SampleService _samples;
    private readonly AnalysisProcessService _processes;

    public SamplesController(SampleService samples, AnalysisProcessService processes)
    {
        _samples = samples;
        _processes = processes;
    }

    [HttpPost("api/samples")]
    public async Task<IActionResult> RegisterSample(RegisterSampleBody body)
    {
        var sampleId = await _samples.RegisterSample(body.PatientId, body.SampleType, body.CollectionDate);
        return CreatedAtAction(nameof(GetSample), new { id = sampleId }, new RegisterSampleResponse(sampleId));
    }

    [HttpGet("api/samples/by-barcode/{barcode}")]
    public async Task<ActionResult<SampleDetail>> FindByBarcode(string barcode) =>
        Ok(await _samples.FindByBarcode(barcode));

    [HttpGet("api/samples/{id:int}")]
    public async Task<ActionResult<SampleDetail>> GetSample(int id) =>
        Ok(await _samples.GetSample(id));

    [HttpGet("api/samples/{id:int}/processes")]
    public async Task<ActionResult<IReadOnlyList<ProcessSummary>>> ListProcesses(int id) =>
        Ok(await _processes.ListProcessesBySample(id));

    [HttpPost("api/samples/{id:int}/receive")]
    public async Task<IActionResult> ReceiveSample(int id)
    {
        await _samples.ReceiveSample(id);
        return NoContent();
    }

    [HttpPost("api/samples/{id:int}/complete")]
    public async Task<IActionResult> CompleteSample(int id)
    {
        await _samples.CompleteSample(id);
        return NoContent();
    }

    [HttpPost("api/samples/{id:int}/cancel")]
    public async Task<IActionResult> CancelSample(int id)
    {
        await _samples.CancelSample(id);
        return NoContent();
    }
}
