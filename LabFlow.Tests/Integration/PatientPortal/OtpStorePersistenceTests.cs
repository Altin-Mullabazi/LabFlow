using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>The OTP store on PostgreSQL: single-statement changes that stay correct under parallel calls.</summary>
[Collection(PostgreSqlCollection.Name)]
public class OtpStorePersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
    private static readonly OtpOptions Options = new();

    private readonly PostgreSqlFixture _db;
    private readonly ServiceProvider _services;

    public OtpStorePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => db.NewContext());
        services.AddSingleton(Options);
        services.AddPatientPortalInfrastructure();
        _services = services.BuildServiceProvider();
    }

    /// <summary>A store with its own DbContext, like one HTTP request.</summary>
    private IOtpStore Store() => _services.CreateScope().ServiceProvider.GetRequiredService<IOtpStore>();

    private static string NewSubject() => "S" + Guid.NewGuid().ToString("N")[..20];

    private async Task<OtpChallenge> Saved(string? subject = null, DateTime? createdAt = null, OtpPurpose purpose = OtpPurpose.PortalLogin)
    {
        var challenge = OtpChallenge.Create(purpose, subject ?? NewSubject(), "aGFzaA==", "c2FsdA==", createdAt ?? Now, Options);
        await Store().Save(challenge);
        return challenge;
    }

    private async Task<OtpChallenge> Reload(int id)
    {
        await using var ctx = _db.NewContext();
        return await ctx.Set<OtpChallenge>().AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private Task<bool> Fail(int id, DateTime? at = null) =>
        Store().RegisterFailedAttempt(id, at ?? Now.AddMinutes(1), Options.MaxFailedAttempts, Options.LockDuration);

    [Fact]
    public async Task Save_assigns_an_id_and_stores_every_value()
    {
        var challenge = await Saved();

        Assert.True(challenge.Id > 0);
        var stored = await Reload(challenge.Id);
        Assert.Equal((challenge.Purpose, challenge.Subject, "aGFzaA==", "c2FsdA==", Now, Now.AddMinutes(5), 0),
            (stored.Purpose, stored.Subject, stored.Hash, stored.Salt, stored.CreatedAt, stored.ExpiresAt, stored.FailedAttempts));
        Assert.Equal(((DateTime?)null, (DateTime?)null), (stored.ConsumedAt, stored.LockedUntil));

        await using var ctx = _db.NewContext();
        Assert.Equal("PortalLogin", await ctx.Database
            .SqlQuery<string>($"SELECT purpose AS \"Value\" FROM otp_challenge WHERE id = {challenge.Id}").SingleAsync());
    }

    [Fact]
    public async Task GetLatest_returns_the_newest_challenge_of_that_purpose_and_subject_only()
    {
        var subject = NewSubject();
        await Saved(subject, Now.AddMinutes(-10));
        var sameTimeFirst = await Saved(subject, Now);
        var newest = await Saved(subject, Now); // same CreatedAt: the higher id wins
        await Saved(subject, Now.AddMinutes(1), OtpPurpose.PhoneVerification);
        await Saved(NewSubject(), Now.AddMinutes(2));

        var latest = await Store().GetLatest(OtpPurpose.PortalLogin, subject);

        Assert.True(newest.Id > sameTimeFirst.Id);
        Assert.Equal(newest.Id, latest!.Id);
        Assert.Null(await Store().GetLatest(OtpPurpose.PortalLogin, NewSubject()));
    }

    [Fact]
    public async Task CountRequestsSince_counts_only_the_subject_purpose_and_period()
    {
        var subject = NewSubject();
        await Saved(subject, Now.AddMinutes(-61));
        await Saved(subject, Now.AddMinutes(-60)); // exactly at the start of the period: counted
        await Saved(subject, Now.AddMinutes(-5));
        await Saved(subject, Now, OtpPurpose.PhoneVerification);
        await Saved(NewSubject(), Now);

        Assert.Equal(2, await Store().CountRequestsSince(OtpPurpose.PortalLogin, subject, Now.AddHours(-1)));
    }

    [Fact]
    public async Task TryConsume_succeeds_once_and_then_fails()
    {
        var challenge = await Saved();

        Assert.True(await Store().TryConsume(challenge.Id, Now.AddMinutes(1)));
        Assert.False(await Store().TryConsume(challenge.Id, Now.AddMinutes(2)));
        Assert.Equal(Now.AddMinutes(1), (await Reload(challenge.Id)).ConsumedAt);
    }

    [Fact]
    public async Task Twenty_parallel_TryConsume_calls_give_exactly_one_true()
    {
        var challenge = await Saved();

        var results = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => Task.Run(() => Store().TryConsume(challenge.Id, Now.AddMinutes(1)))));

        Assert.Single(results, r => r);
    }

    [Fact]
    public async Task TryConsume_of_an_expired_challenge_fails_also_exactly_at_the_expiry()
    {
        var challenge = await Saved();

        Assert.False(await Store().TryConsume(challenge.Id, challenge.ExpiresAt));
        Assert.False(await Store().TryConsume(challenge.Id, challenge.ExpiresAt.AddSeconds(1)));
        Assert.Null((await Reload(challenge.Id)).ConsumedAt);
    }

    [Fact]
    public async Task TryConsume_of_an_unknown_challenge_fails()
    {
        Assert.False(await Store().TryConsume(int.MaxValue, Now));
    }

    [Fact]
    public async Task Failed_attempts_1_to_4_return_false_the_5th_locks_and_a_locked_challenge_cannot_be_consumed()
    {
        var challenge = await Saved();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            Assert.False(await Fail(challenge.Id));
        }

        Assert.True(await Fail(challenge.Id, Now.AddMinutes(2)));

        var locked = await Reload(challenge.Id);
        Assert.Equal((5, (DateTime?)Now.AddMinutes(17)), (locked.FailedAttempts, locked.LockedUntil));
        Assert.False(await Store().TryConsume(challenge.Id, Now.AddMinutes(3)));
        Assert.False(await Fail(challenge.Id, Now.AddMinutes(3))); // already locked: not changed
        Assert.Equal(5, (await Reload(challenge.Id)).FailedAttempts);
    }

    [Fact]
    public async Task Twenty_parallel_failed_attempts_count_exactly_up_to_the_limit_and_only_one_sets_the_lock()
    {
        var challenge = await Saved();

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Fail(challenge.Id))));

        Assert.Single(results, r => r);
        var stored = await Reload(challenge.Id);
        // The calls after the lock see a locked challenge and change nothing.
        Assert.Equal(Options.MaxFailedAttempts, stored.FailedAttempts);
        Assert.NotNull(stored.LockedUntil);
    }

    [Fact]
    public async Task RegisterFailedAttempt_on_a_consumed_or_expired_challenge_does_nothing()
    {
        var consumed = await Saved();
        Assert.True(await Store().TryConsume(consumed.Id, Now.AddMinutes(1)));
        var expired = await Saved();

        Assert.False(await Fail(consumed.Id));
        Assert.False(await Fail(expired.Id, expired.ExpiresAt));

        Assert.Equal((0, (DateTime?)null), ((await Reload(consumed.Id)).FailedAttempts, (await Reload(consumed.Id)).LockedUntil));
        Assert.Equal(0, (await Reload(expired.Id)).FailedAttempts);
    }

    [Fact]
    public async Task The_store_does_not_save_other_changes_tracked_by_the_same_context()
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        var store = scope.ServiceProvider.GetRequiredService<IOtpStore>();
        var other = OtpChallenge.Create(OtpPurpose.PortalLogin, NewSubject(), "aA==", "cw==", Now, Options);
        db.Add(other);

        await store.Save(OtpChallenge.Create(OtpPurpose.PortalLogin, NewSubject(), "aA==", "cw==", Now, Options));

        Assert.Null(await Store().GetLatest(OtpPurpose.PortalLogin, other.Subject));
    }
}
