using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Tests.Integration.Concurrency;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>Creates real patients, analysis types and analysis requests with unique keys, for tests that need them.</summary>
public static class TestPatientPortal
{
    public static readonly DateTime RequestedAt = new(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);

    public static string NewPersonalNumber() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();

    public static string NewCode() => "T" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    public static async Task<int> CreatePatient(PostgreSqlFixture db)
    {
        var patient = Patient.Register(NewPersonalNumber(), "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female,
            PhoneNumber.Parse("044 123 456", "+383"), "", new DateOnly(2026, 12, 16));
        await Save(db, patient);
        return patient.Id;
    }

    public static async Task<int> CreateAnalysisType(PostgreSqlFixture db)
    {
        var type = AnalysisType.Create(NewCode(), "Complete blood count", "Differential", "Blood", 30);
        await Save(db, type);
        return type.Id;
    }

    /// <summary>A registered request of a new patient for one new analysis type.</summary>
    public static async Task<int> CreateRequest(PostgreSqlFixture db)
    {
        var patientId = await CreatePatient(db);
        var typeId = await CreateAnalysisType(db);
        var request = AnalysisRequest.Create(patientId, RequestedAt, "", [(typeId, Priority.Routine)]);
        await Save(db, request);
        return request.Id;
    }

    private static async Task Save(PostgreSqlFixture db, object aggregate)
    {
        await using var ctx = db.NewContext();
        ctx.Add(aggregate);
        await UnitOfWork(ctx).SaveChanges();
    }
}
