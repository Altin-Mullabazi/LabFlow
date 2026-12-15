using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>The AnalysisType aggregate and its repository on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisTypePersistenceTests
{
    private readonly PostgreSqlFixture _db;

    public AnalysisTypePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_type_is_saved_with_version_zero_and_read_back_by_id_and_code()
    {
        var code = NewCode();
        var type = AnalysisType.Create(code, "Complete blood count", "Differential", "Blood", 30);
        await Save(type);

        using var read = Scope();
        var byId = await Repository(read).GetById(type.Id);
        var byCode = await Repository(read).GetByCode(" " + code + " ");

        Assert.NotNull(byId);
        Assert.Equal(0, byId.Version);
        Assert.Equal(code, byId.Code);
        Assert.Equal("Complete blood count", byId.Name);
        Assert.Equal("Differential", byId.Description);
        Assert.Equal("Blood", byId.RequiredSampleType);
        Assert.Equal(30, byId.PlannedDuration);
        Assert.Equal(type.Id, byCode!.Id);
        Assert.Null(await Repository(read).GetById(int.MaxValue));
        Assert.Null(await Repository(read).GetByCode("does-not-exist"));
    }

    [Fact]
    public async Task GetByIds_returns_the_existing_types_and_skips_unknown_ids()
    {
        var a = AnalysisType.Create(NewCode(), "A", "D", "Blood", 10);
        var b = AnalysisType.Create(NewCode(), "B", "D", "Urine", 20);
        var c = AnalysisType.Create(NewCode(), "C", "D", "Serum", 30);
        await Save(a);
        await Save(b);
        await Save(c);

        using var read = Scope();
        var found = await Repository(read).GetByIds([c.Id, a.Id, int.MaxValue, a.Id]);

        Assert.Equal([a.Id, c.Id], found.Select(t => t.Id));
        Assert.Empty(await Repository(read).GetByIds([]));
    }

    [Fact]
    public async Task List_returns_all_types_ordered_by_name()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var second = AnalysisType.Create(NewCode(), "zz-list-b-" + suffix, "D", "Blood", 10);
        var first = AnalysisType.Create(NewCode(), "zz-list-a-" + suffix, "D", "Blood", 10);
        await Save(second);
        await Save(first);

        using var read = Scope();
        var all = await Repository(read).List();

        var mine = all.Where(t => t.Name.EndsWith(suffix, StringComparison.Ordinal)).Select(t => t.Id).ToList();
        Assert.Equal([first.Id, second.Id], mine);
    }

    [Fact]
    public async Task Update_after_saving_increments_the_version()
    {
        var type = AnalysisType.Create(NewCode(), "Glucose", "Fasting glucose", "Blood", 15);
        await Save(type);

        using (var scope = Scope())
        {
            var loaded = (await Repository(scope).GetById(type.Id))!;
            loaded.Update("Glucose", "Fasting glucose", "Serum", 20);
            await UnitOfWork(Context(scope)).SaveChanges();
        }

        using var read = Scope();
        var updated = (await Repository(read).GetById(type.Id))!;
        Assert.Equal("Serum", updated.RequiredSampleType);
        Assert.Equal(20, updated.PlannedDuration);
        Assert.Equal(1, updated.Version);
    }

    [Fact]
    public async Task A_duplicate_code_is_a_conflict()
    {
        var code = NewCode();
        await Save(AnalysisType.Create(code, "First", "D", "Blood", 10));

        await Assert.ThrowsAsync<ConflictException>(() => Save(AnalysisType.Create(code, "Second", "D", "Blood", 10)));
    }

    private async Task Save(AnalysisType type)
    {
        using var scope = Scope();
        await Repository(scope).Add(type);
        await UnitOfWork(Context(scope)).SaveChanges();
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

    private static IAnalysisTypeRepository Repository(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IAnalysisTypeRepository>();

    private static string NewCode() => "T" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
}
