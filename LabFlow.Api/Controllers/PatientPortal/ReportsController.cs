using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Controllers.PatientPortal;

public sealed record IssueReportResponse(int ReportId);

/// <summary>
/// Reports for laboratory staff (M1). Any staff member gets past the policy; the allowed roles are checked by
/// <see cref="ReportService"/>, and its exceptions are turned into HTTP responses by HttpExceptionHandler.
/// </summary>
[ApiController]
[Authorize(Policy = StaffPolicies.Staff)]
public sealed class ReportsController : ControllerBase
{
    private readonly ReportService _reports;

    public ReportsController(ReportService reports)
    {
        _reports = reports;
    }

    [HttpPost("api/requests/{id:int}/reports")]
    public async Task<IActionResult> IssueReport(int id)
    {
        var reportId = await _reports.IssueReport(id);
        return CreatedAtAction(nameof(GetRequestReports), new { id }, new IssueReportResponse(reportId));
    }

    [HttpGet("api/requests/{id:int}/reports")]
    public async Task<ActionResult<IReadOnlyList<ReportSummary>>> GetRequestReports(int id) =>
        Ok(await _reports.GetRequestReports(id));

    [HttpPost("api/reports/{id:int}/revoke")]
    public async Task<IActionResult> RevokeReport(int id)
    {
        await _reports.RevokeReport(id);
        return NoContent();
    }

    [HttpPost("api/reports/{id:int}/resend-notification")]
    public async Task<IActionResult> ResendReportNotification(int id)
    {
        await _reports.ResendReportNotification(id);
        return NoContent();
    }
}
