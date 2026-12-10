using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using Xunit;

namespace LabFlow.Tests.Application.Shared.Auth;

public class StaffAuthServiceTests
{
    private readonly FakeStaffAccountGateway _accounts = new();
    private readonly StaffAuthService _service;

    public StaffAuthServiceTests()
    {
        _service = new StaffAuthService(_accounts, new FakeStaffTokenService());
        _accounts.Add(7, "tech@labflow.test", "Correct-Pass-1");
    }

    [Fact]
    public async Task Login_with_correct_credentials_returns_a_token_for_the_employee()
    {
        var result = await _service.Login("tech@labflow.test", "Correct-Pass-1");

        Assert.True(result.Succeeded);
        Assert.Equal("token-7", result.Token!.AccessToken);
        Assert.Null(result.Failure);
    }

    [Fact]
    public async Task Login_with_a_wrong_password_fails_without_a_token()
    {
        var result = await _service.Login("tech@labflow.test", "wrong");

        Assert.False(result.Succeeded);
        Assert.Equal(StaffLoginFailure.InvalidCredentials, result.Failure);
    }

    [Fact]
    public async Task Login_with_an_unknown_email_fails_like_a_wrong_password()
    {
        var result = await _service.Login("nobody@labflow.test", "Correct-Pass-1");

        Assert.Equal(StaffLoginFailure.InvalidCredentials, result.Failure);
    }

    [Fact]
    public async Task Login_to_a_deactivated_account_fails()
    {
        _accounts.Get(7).IsActive = false;

        var result = await _service.Login("tech@labflow.test", "Correct-Pass-1");

        Assert.False(result.Succeeded);
        Assert.Equal(StaffLoginFailure.Inactive, result.Failure);
    }

    [Fact]
    public async Task Login_to_a_locked_out_account_fails()
    {
        _accounts.Get(7).LockedOut = true;

        var result = await _service.Login("tech@labflow.test", "Correct-Pass-1");

        Assert.Equal(StaffLoginFailure.LockedOut, result.Failure);
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("tech@labflow.test", "")]
    public async Task Login_requires_email_and_password(string email, string password)
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.Login(email, password));
    }

    [Fact]
    public async Task ChangePassword_with_the_correct_current_password_changes_it()
    {
        await _service.ChangePassword(7, "Correct-Pass-1", "New-Pass-123");

        Assert.Equal("New-Pass-123", _accounts.Get(7).Password);
    }

    [Fact]
    public async Task ChangePassword_with_a_wrong_current_password_is_rejected()
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.ChangePassword(7, "wrong", "New-Pass-123"));
        Assert.Equal("Correct-Pass-1", _accounts.Get(7).Password);
    }

    [Fact]
    public async Task ChangePassword_rejects_a_new_password_that_breaks_the_policy()
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ChangePassword(7, "Correct-Pass-1", "short"));
        Assert.Contains("Too short.", ex.Message);
    }

    [Fact]
    public async Task ChangePassword_rejects_the_same_password()
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.ChangePassword(7, "Correct-Pass-1", "Correct-Pass-1"));
    }

    [Fact]
    public async Task ChangePassword_for_an_employee_without_account_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.ChangePassword(99, "Correct-Pass-1", "New-Pass-123"));
    }
}
