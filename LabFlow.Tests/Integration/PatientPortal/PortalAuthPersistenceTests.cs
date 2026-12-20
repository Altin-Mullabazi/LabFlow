using System.Text.RegularExpressions;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>PortalAuthService with the real OTP store, hasher, generator and patient token on PostgreSQL; SMS is faked.</summary>
[Collection(PostgreSqlCollection.Name)]
public class PortalAuthPersistenceTests
{
    private readonly PostgreSqlFixture _db;
    private readonly FakeSmsSender _sms = new();
    private readonly ServiceProvider _services;

    public PortalAuthPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<IClock>(new MovableClock(DateTime.UtcNow));
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<ISmsSender>(_sms);
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new StaffTokenOptions { Key = new string('k', 48) }));
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private PortalAuthService Service() => _services.CreateScope().ServiceProvider.GetRequiredService<PortalAuthService>();

    private async Task<string> VerifiedPatient()
    {
        var id = await TestPatientPortal.CreatePatient(_db);
        await using var ctx = _db.NewContext();
        var patient = await ctx.Set<Patient>().SingleAsync(p => p.Id == id);
        patient.VerifyPhone(DateTime.UtcNow.AddDays(-1));
        await ctx.SaveChangesAsync();
        return patient.PersonalNumber;
    }

    [Fact]
    public async Task Request_and_verify_give_a_token_and_audit_rows_without_the_code()
    {
        var personalNumber = await VerifiedPatient();
        await Service().RequestOtp(personalNumber);
        var code = Regex.Match(Assert.Single(_sms.Sent).Message, @"\b\d{6}\b").Value;

        var token = await Service().VerifyOtp(personalNumber, code);

        Assert.False(string.IsNullOrEmpty(token.AccessToken));
        await using var check = _db.NewContext();
        var patientId = (await check.Set<Patient>().SingleAsync(p => p.PersonalNumber == personalNumber)).Id;
        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .Where(e => e.EntityType == nameof(Patient) && e.EntityId == patientId).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(["Portal.OtpRequested", "Portal.OtpVerified"], audit.Select(e => e.Action));
        Assert.All(audit, e => Assert.Null(e.Details));
    }

    [Fact]
    public async Task Two_simultaneous_verifications_with_the_right_code_exactly_one_succeeds()
    {
        var personalNumber = await VerifiedPatient();
        await Service().RequestOtp(personalNumber);
        var code = Regex.Match(Assert.Single(_sms.Sent).Message, @"\b\d{6}\b").Value;
        // Both callers check the code before either consumes it, so only the atomic TryConsume decides.
        using var barrier = new Barrier(2);
        var a = ServiceWithBarrier(barrier);
        var b = ServiceWithBarrier(barrier);

        var outcomes = await Task.WhenAll(
            Task.Run(() => Capture(() => a.VerifyOtp(personalNumber, code))),
            Task.Run(() => Capture(() => b.VerifyOtp(personalNumber, code))));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ForbiddenException);
    }

    private PortalAuthService ServiceWithBarrier(Barrier barrier)
    {
        var sp = _services.CreateScope().ServiceProvider;
        return ActivatorUtilities.CreateInstance<PortalAuthService>(sp,
            new BarrierHasher(sp.GetRequiredService<IOtpHasher>(), barrier));
    }

    /// <summary>The real hasher; after a successful Verify it waits for the other caller.</summary>
    private sealed class BarrierHasher(IOtpHasher inner, Barrier barrier) : IOtpHasher
    {
        public string NewSalt() => inner.NewSalt();

        public string Hash(string code, string salt) => inner.Hash(code, salt);

        public bool Verify(string code, string salt, string hash)
        {
            var ok = inner.Verify(code, salt, hash);
            if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("The other caller did not verify the code.");
            }

            return ok;
        }
    }

    private static async Task<Exception?> Capture(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}
