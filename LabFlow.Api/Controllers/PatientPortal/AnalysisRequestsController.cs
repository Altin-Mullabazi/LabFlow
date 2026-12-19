using System.Text.Json.Serialization;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Domain.PatientPortal.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.PatientPortal;

/// <summary>One analysis of a new request; the priority is given by name ("Routine", "Urgent") or number.</summary>
public sealed record NewRequestedAnalysisBody(
    int AnalysisTypeId,
    [property: JsonConverter(typeof(JsonStringEnumConverter<Priority>))] Priority Priority);

public sealed record CreateRequestBody(int PatientId, IReadOnlyList<NewRequestedAnalysisBody> Items, string? ClinicalNotes);

public sealed record CreateRequestResponse(int RequestId);

public sealed record ReopenRequestedAnalysisBody(string Reason);

/// <summary>
/// Analysis requests for laboratory staff (M1). Any staff member gets past the policy; the allowed roles are checked
/// by <see cref="AnalysisRequestService"/>, and its exceptions are turned into HTTP responses by HttpExceptionHandler.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class AnalysisRequestsController : ControllerBase
{
    private readonly AnalysisRequestService _requests;

    public AnalysisRequestsController(AnalysisRequestService requests)
    {
        _requests = requests;
    }

    [HttpPost("api/requests")]
    public async Task<IActionResult> CreateRequest(CreateRequestBody body)
    {
        var items = (body.Items ?? []).Select(i => new NewRequestedAnalysis(i.AnalysisTypeId, i.Priority)).ToList();
        var requestId = await _requests.CreateRequest(body.PatientId, items, body.ClinicalNotes);
        return CreatedAtAction(nameof(GetRequest), new { id = requestId }, new CreateRequestResponse(requestId));
    }

    [HttpPost("api/requests/{id:int}/cancel")]
    public async Task<IActionResult> CancelRequest(int id)
    {
        await _requests.CancelRequest(id);
        return NoContent();
    }

    [HttpPost("api/requests/{id:int}/recalculate")]
    public async Task<IActionResult> RecalculateRequestStatus(int id)
    {
        await _requests.RecalculateRequestStatus(id);
        return NoContent();
    }

    [HttpGet("api/requests/{id:int}")]
    public async Task<ActionResult<RequestDetail>> GetRequest(int id) =>
        Ok(await _requests.GetRequest(id));

    [HttpGet("api/patients/{patientId:int}/requests")]
    public async Task<ActionResult<IReadOnlyList<RequestSummary>>> ListRequestsByPatient(
        int patientId, [FromQuery] bool onlyOpen = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Ok(await _requests.ListRequestsByPatient(patientId, onlyOpen, page, pageSize));

    [HttpPost("api/requested-analyses/{id:int}/cancel")]
    public async Task<IActionResult> CancelRequestedAnalysis(int id)
    {
        await _requests.CancelRequestedAnalysis(id);
        return NoContent();
    }

    [HttpPost("api/requested-analyses/{id:int}/reopen")]
    public async Task<IActionResult> ReopenRequestedAnalysis(int id, ReopenRequestedAnalysisBody body)
    {
        await _requests.ReopenRequestedAnalysis(id, body.Reason);
        return NoContent();
    }
}
