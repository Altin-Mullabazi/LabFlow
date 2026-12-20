using LabFlow.Api.Middleware;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LabFlow.Api.Controllers.PatientPortal;

public sealed record RequestOtpBody(string PersonalNumber);

public sealed record VerifyOtpBody(string PersonalNumber, string Code);

/// <summary>
/// The patient portal (DDD 1.12). Login is anonymous and rate limited per IP with the existing portal policy
/// (5 per minute). DDD proposes 20 per 15 minutes for verification; that is an open item. The report and request
/// endpoints (/api/portal/reports, /api/portal/requests) accept only patient tokens: the staff scheme is not tried there, so a staff token gets 401.
/// </summary>
[ApiController]
public sealed class PortalController : ControllerBase
{
    private readonly PortalAuthService _auth;
    private readonly ReportService _reports;
    private readonly AnalysisRequestService _requests;

    public PortalController(PortalAuthService auth, ReportService reports, AnalysisRequestService requests)
    {
        _auth = auth;
        _reports = reports;
        _requests = requests;
    }

    /// <summary>Always 202 with an empty body: the response never tells whether the personal number exists.</summary>
    [HttpPost("api/portal/otp")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalRateLimiting.PolicyName)]
    public async Task<IActionResult> RequestOtp(RequestOtpBody body)
    {
        await _auth.RequestOtp(body.PersonalNumber);
        return Accepted();
    }

    [HttpPost("api/portal/otp/verify")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalRateLimiting.PolicyName)]
    public async Task<ActionResult<AuthToken>> VerifyOtp(VerifyOtpBody body) =>
        Ok(await _auth.VerifyOtp(body.PersonalNumber, body.Code));

    [HttpGet("api/portal/reports")]
    [Authorize(AuthenticationSchemes = PatientSecurity.Scheme, Policy = PatientPolicies.Patient)]
    public async Task<ActionResult<IReadOnlyList<ReportSummary>>> GetMyReports() => Ok(await _reports.GetMyReports());

    [HttpGet("api/portal/reports/{id:int}")]
    [Authorize(AuthenticationSchemes = PatientSecurity.Scheme, Policy = PatientPolicies.Patient)]
    public async Task<ActionResult<PortalReportDetail>> GetMyReport(int id) => Ok(await _reports.GetMyReport(id));

    [HttpGet("api/portal/requests")]
    [Authorize(AuthenticationSchemes = PatientSecurity.Scheme, Policy = PatientPolicies.Patient)]
    public async Task<ActionResult<IReadOnlyList<PortalRequestSummary>>> GetMyRequests() =>
        Ok(await _requests.GetMyRequests());
}
