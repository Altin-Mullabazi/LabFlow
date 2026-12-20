using System.Text.RegularExpressions;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Application.LabProcessing;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>PatientService with the real repositories, OTP store, hasher and generator on PostgreSQL; SMS is faked.</summary>
[Collection(PostgreSqlCollection.Name)]
public class PatientServicePersistenceTests
{
    private const int EmployeeId = 30;

    private readonly PostgreSqlFixture _db;
    private readonly FakeSmsSender _sms = new();
    private readonly MovableClock _clock = new(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
    private readonly ServiceProvider _services;

    public PatientServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<IClock>(_clock);
        services.AddSingleton<ICurrentUser>(FakeCurrentUser.Staff(EmployeeId, Roles.LabEmployee));
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<ISmsSender>(_sms);
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>A service with its own DbContext, like one HTTP request.</summary>
    private PatientService Service() => _services.CreateScope().ServiceProvider.GetRequiredService<PatientService>();

    private Task<int> Register(string personalNumber) =>
        Service().RegisterPatient(personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female, "044 123 456", "Prishtina");

    private string LastCode() => Regex.Match(_sms.Sent[^1].Message, @"\b\d{6}\b").Value;

    [Fact]
    public async Task Register_find_change_phone_send_code_and_confirm()
    {
        var personalNumber = TestPatientPortal.NewPersonalNumber();

        var id = await Register(personalNumber);
        var found = await Service().FindPatient(personalNumber);
        Assert.Equal((id, "Female"), (found.PatientId, found.Gender));

        await Service().ChangePatientPhone(id, "049 222 333");
        await Service().SendPhoneCode(id);
        var sms = Assert.Single(_sms.Sent);
        Assert.Equal("+38349222333", sms.To.Value);
        await Assert.ThrowsAsync<ValidationException>(() => Service().ConfirmPhone(id, "not-it"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Service().ConfirmPhone(id, LastCode());

        await using var check = _db.NewContext();
        var patient = await check.Set<Patient>().AsNoTracking().SingleAsync(p => p.Id == id);
        Assert.Equal(("+38349222333", (DateTime?)_clock.UtcNow), (patient.Phone.Value, patient.PhoneVerifiedAt));

        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .Where(e => e.EntityType == nameof(Patient) && e.EntityId == id).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(["Patient.Register", "Patient.ChangePhone", "Patient.VerifyPhone"], audit.Select(e => e.Action));
        Assert.All(audit, e => Assert.True(e.Details is null || !e.Details.Any(char.IsDigit)));

        var challenge = await check.Set<OtpChallenge>().AsNoTracking().SingleAsync(c => c.Subject == $"{id}:+38349222333");
        Assert.Equal((1, (DateTime?)_clock.UtcNow), (challenge.FailedAttempts, challenge.ConsumedAt));
        Assert.DoesNotContain(LastCode(), challenge.Hash + challenge.Salt);

        await Assert.ThrowsAsync<ValidationException>(() => Service().ConfirmPhone(id, LastCode()));
    }

    [Fact]
    public async Task A_registered_personal_number_is_a_Conflict()
    {
        var personalNumber = TestPatientPortal.NewPersonalNumber();
        await Register(personalNumber);

        await Assert.ThrowsAsync<ConflictException>(() => Register(personalNumber));

        await using var check = _db.NewContext();
        Assert.Equal(1, await check.Set<Patient>().CountAsync(p => p.PersonalNumber == personalNumber));
    }
}
