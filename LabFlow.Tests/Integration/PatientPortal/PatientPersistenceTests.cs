using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>The Patient aggregate and its repository on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class PatientPersistenceTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public PatientPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_patient_is_saved_with_version_zero_and_read_back_with_the_phone()
    {
        var personalNumber = NewPersonalNumber();
        var patient = New(personalNumber, "044 123 456", null);
        using (var scope = Scope())
        {
            await Repository(scope).Add(patient);
            await UnitOfWork(Context(scope)).SaveChanges();
        }

        using var read = Scope();
        var byId = await Repository(read).GetById(patient.Id);
        var byNumber = await Repository(read).FindByPersonalNumber(" " + personalNumber + " ");

        Assert.NotNull(byId);
        Assert.Equal(0, byId.Version);
        Assert.Equal(personalNumber, byId.PersonalNumber);
        Assert.Equal("Arta", byId.FirstName);
        Assert.Equal("Krasniqi", byId.LastName);
        Assert.Equal(new DateOnly(1990, 5, 1), byId.DateOfBirth);
        Assert.Equal(Gender.Female, byId.Gender);
        Assert.Equal("+38344123456", byId.Phone.Value);
        Assert.Equal("", byId.Address);
        Assert.Null(byId.PhoneVerifiedAt);
        Assert.Equal(patient.Id, byNumber!.Id);
        Assert.Null(await Repository(read).GetById(int.MaxValue));
        Assert.Null(await Repository(read).FindByPersonalNumber("does-not-exist"));
    }

    [Fact]
    public async Task ChangePhone_after_saving_clears_PhoneVerifiedAt_in_the_database()
    {
        var patient = New(NewPersonalNumber(), "044 123 456", "Prishtinë");
        patient.VerifyPhone(Now);
        await Save(patient);

        using (var scope = Scope())
        {
            var loaded = (await Repository(scope).GetById(patient.Id))!;
            Assert.Equal(Now, loaded.PhoneVerifiedAt);
            loaded.ChangePhone(PhoneNumber.Parse("049 987 654", "+383"));
            await UnitOfWork(Context(scope)).SaveChanges();
        }

        using var read = Scope();
        var changed = (await Repository(read).GetById(patient.Id))!;
        Assert.Equal("+38349987654", changed.Phone.Value);
        Assert.Null(changed.PhoneVerifiedAt);
        Assert.False(changed.IsPhoneVerified);
        Assert.Equal(1, changed.Version);
    }

    [Fact]
    public async Task A_duplicate_personal_number_is_a_conflict()
    {
        var personalNumber = NewPersonalNumber();
        await Save(New(personalNumber, "044 123 456", ""));

        await Assert.ThrowsAsync<ConflictException>(() => Save(New(personalNumber, "049 987 654", "")));
    }

    private static Patient New(string personalNumber, string phone, string? address) =>
        Patient.Register(personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female,
            PhoneNumber.Parse(phone, "+383"), address!, Today);

    private async Task Save(Patient patient)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(patient);
        await UnitOfWork(ctx).SaveChanges();
    }

    private IServiceScope Scope()
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static TestDbContext Context(IServiceScope scope) =>
        (TestDbContext)scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();

    private static IPatientRepository Repository(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IPatientRepository>();

    private static string NewPersonalNumber() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();
}
