using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabFlow.Api.Security;

public sealed record StaffLoginRequest(string Email, string Password);

public sealed record StaffLoginResponse(string AccessToken, DateTime ExpiresAtUtc);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Staff login and password change. Patients log in through the portal (M1).</summary>
[ApiController]
[Route("api/staff/auth")]
public sealed class StaffAuthController : ControllerBase
{
    private readonly StaffAuthService _auth;
    private readonly ICurrentUser _currentUser;

    public StaffAuthController(StaffAuthService auth, ICurrentUser currentUser)
    {
        _auth = auth;
        _currentUser = currentUser;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(StaffLoginRequest request)
    {
        var result = await _auth.Login(request.Email, request.Password);
        if (result.Token is { } token)
        {
            return Ok(new StaffLoginResponse(token.AccessToken, token.ExpiresAtUtc));
        }

        var detail = result.Failure switch
        {
            StaffLoginFailure.LockedOut => "The account is temporarily locked after failed attempts. Try again later.",
            StaffLoginFailure.Inactive => "The account is deactivated.",
            _ => "The email or password is not correct."
        };
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Login failed", detail: detail);
    }

    [HttpPost("change-password")]
    [Authorize(Policy = StaffPolicies.Staff)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        await _auth.ChangePassword(_currentUser.EmployeeId!.Value, request.CurrentPassword, request.NewPassword);
        return NoContent();
    }
}
