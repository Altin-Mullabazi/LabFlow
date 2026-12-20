using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>The Sample aggregate and its repository on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class SamplePersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CollectedAt = Now.AddHours(-2);

    private readonly PostgreSqlFixture _db;

    public SamplePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_sample_is_saved_and_read_back_through_the_repository()
    {
        var employeeId = await TestEmployees.Create(_db);
        var patientId = await TestReferences.Patient(_db);
        var barcode = NewBarcode();
        int id;
        using (var scope = Scope())
        {
            var sample = Sample.Collect(patientId, "Blood", CollectedAt, employeeId, barcode, Now);
            await Repository(scope).Add(sample);
            await UnitOfWork(Context(scope)).SaveChanges();
            id = sample.Id;
        }

        using var read = Scope();
        var loaded = await Repository(read).GetById(id);

        Assert.NotNull(loaded);
        Assert.Equal(patientId, loaded.PatientId);
        Assert.Equal("Blood", loaded.SampleType);
        Assert.Equal(CollectedAt, loaded.CollectionDate);
        Assert.Equal(employeeId, loaded.CollectedByEmployeeId);
        Assert.Equal(barcode, loaded.Barcode);
        Assert.Equal(SampleStatus.Collected, loaded.Status);
        Assert.Equal(0, loaded.Version);
        Assert.Null(await Repository(read).GetById(int.MaxValue));
    }

    [Fact]
    public async Task FindByBarcode_finds_the_sample_by_its_trimmed_barcode()
    {
        var barcode = NewBarcode();
        var id = await Save(Sample.Collect(await TestReferences.Patient(_db), "Urine", CollectedAt, await TestEmployees.Create(_db), barcode, Now));

        using var scope = Scope();

        Assert.Equal(id, (await Repository(scope).FindByBarcode("  " + barcode + " "))!.Id);
        Assert.Null(await Repository(scope).FindByBarcode(NewBarcode()));
    }

    [Fact]
    public async Task A_duplicate_barcode_is_a_conflict()
    {
        var employeeId = await TestEmployees.Create(_db);
        var patientId = await TestReferences.Patient(_db);
        var barcode = NewBarcode();
        await Save(Sample.Collect(patientId, "Blood", CollectedAt, employeeId, barcode, Now));

        // A real patient, so the conflict comes from the barcode, not from sample.patient_id.
        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Sample.Collect(patientId, "Urine", CollectedAt, employeeId, barcode, Now)));
    }

    [Fact]
    public async Task A_collector_that_is_not_an_employee_is_a_conflict()
    {
        var patientId = await TestReferences.Patient(_db); // so the conflict comes from the collector

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(Sample.Collect(patientId, "Blood", CollectedAt, int.MaxValue, NewBarcode(), Now)));
    }

    [Fact]
    public async Task A_status_change_increments_the_version_and_is_stored_as_text()
    {
        var id = await Save(Sample.Collect(await TestReferences.Patient(_db), "Blood", CollectedAt, await TestEmployees.Create(_db), NewBarcode(), Now));

        await using (var ctx = _db.NewContext())
        {
            var sample = await ctx.Set<Sample>().SingleAsync(s => s.Id == id);
            sample.Receive(Now);
            await UnitOfWork(ctx).SaveChanges();
        }

        await using var check = _db.NewContext();
        var saved = await check.Set<Sample>().AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(SampleStatus.Received, saved.Status);
        Assert.Equal(1, saved.Version);
        var statusText = await check.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM sample WHERE id = {id}")
            .SingleAsync();
        Assert.Equal("Received", statusText);
    }

    private async Task<int> Save(Sample sample)
    {
        await using var ctx = _db.NewContext();
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();
        return sample.Id;
    }

    private IServiceScope Scope()
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddLabProcessingInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static ISampleRepository Repository(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISampleRepository>();

    private static TestDbContext Context(IServiceScope scope) => (TestDbContext)scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();

    private static string NewBarcode() => "BC-" + Guid.NewGuid().ToString("N")[..16];
}
