using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

public class PatientTokenServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow { get; } = now;
    }

    private static readonly StaffTokenOptions Options = new() { Key = new string('k', 48) };

    /// <summary>The service is internal: resolved through the real registration.</summary>
    private static ITokenService Service(StaffTokenOptions? options = null, DateTime? now = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(options ?? Options));
        services.AddSingleton<IClock>(new FixedClock(now ?? DateTime.UtcNow));
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ITokenService>();
    }

    private static TokenValidationParameters Parameters(string audience, string? key = null) => new()
    {
        ValidIssuer = Options.Issuer,
        ValidAudience = audience,
        IssuerSigningKey = StaffTokenService.CreateSigningKey(new StaffTokenOptions { Key = key ?? Options.Key })
    };

    [Fact]
    public async Task The_token_has_the_patient_id_the_patient_kind_the_patient_audience_and_the_given_lifetime()
    {
        var now = DateTime.UtcNow;
        var token = Service(now: now).IssuePatientToken(42, TimeSpan.FromMinutes(15));

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.AccessToken, Parameters(PatientTokenDefaults.Audience));
        Assert.True(result.IsValid, result.Exception?.Message);

        var jwt = new JsonWebToken(token.AccessToken);
        Assert.Equal("42", jwt.Subject);
        Assert.Equal(PatientTokenDefaults.Kind, jwt.GetClaim(PatientTokenDefaults.KindClaim).Value);
        Assert.Equal([PatientTokenDefaults.Audience], jwt.Audiences);
        Assert.Equal([PatientTokenDefaults.KindClaim, "sub"],
            jwt.Claims.Select(c => c.Type).Except(["iss", "aud", "exp", "iat", "nbf"]).Order());
        Assert.Equal(now.AddMinutes(15), token.ExpiresAtUtc);
    }

    [Fact]
    public void The_lifetime_comes_from_the_argument_and_the_time_from_the_clock()
    {
        var token = Service(now: Now).IssuePatientToken(7, TimeSpan.FromMinutes(3));

        Assert.Equal(Now.AddMinutes(3), token.ExpiresAtUtc);
        Assert.Equal(Now.AddMinutes(3), new JsonWebToken(token.AccessToken).ValidTo);
    }

    [Fact]
    public async Task The_token_is_rejected_with_another_key_with_the_staff_audience_or_after_expiry()
    {
        var token = Service(now: Now).IssuePatientToken(42, TimeSpan.FromMinutes(15)).AccessToken;
        var handler = new JsonWebTokenHandler();

        Assert.False((await handler.ValidateTokenAsync(token, Parameters(PatientTokenDefaults.Audience, new string('x', 48)))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(token, Parameters(Options.Audience))).IsValid);
        Assert.False((await handler.ValidateTokenAsync(token, Parameters(PatientTokenDefaults.Audience))).IsValid); // Now is in the past
    }

    [Fact]
    public void A_short_key_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => Service(new StaffTokenOptions { Key = "short" }));
    }
}
