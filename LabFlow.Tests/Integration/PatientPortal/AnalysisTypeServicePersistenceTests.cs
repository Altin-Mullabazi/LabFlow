using LabFlow.Application.PatientPortal;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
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

/// <summary>AnalysisTypeService with the real repository, unit of work and audit log on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisTypeServicePersistenceTests
{
    private const int AdminId = 1;

    private readonly PostgreSqlFixture _db;
    private readonly ServiceProvider _services;

    public AnalysisTypeServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<ICurrentUser>(FakeCurrentUser.Staff(AdminId, Roles.Administrator));
        services.AddSingleton<IClock>(new MovableClock(DateTime.UtcNow));
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>A service with its own DbContext, like one HTTP request.</summary>
    private AnalysisTypeService Service() => _services.CreateScope().ServiceProvider.GetRequiredService<AnalysisTypeService>();

    [Fact]
    public async Task Create_list_and_update_round_trip()
    {
        var code = TestPatientPortal.NewCode();

        var id = await Service().CreateType(code, "Round trip", "Before", "Blood", 30);
        var listed = (await Service().ListTypes()).Single(t => t.AnalysisTypeId == id);
        Assert.Equal((code, "Round trip", "Before", "Blood", 30),
            (listed.Code, listed.Name, listed.Description, listed.RequiredSampleType, listed.PlannedDuration));

        await Service().UpdateType(id, "Round trip 2", "After", "Serum", 45);

        var updated = (await Service().ListTypes()).Single(t => t.AnalysisTypeId == id);
        Assert.Equal((code, "Round trip 2", "After", "Serum", 45),
            (updated.Code, updated.Name, updated.Description, updated.RequiredSampleType, updated.PlannedDuration));

        await using var check = _db.NewContext();
        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .Where(e => e.EntityType == nameof(AnalysisType) && e.EntityId == id).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal([("AnalysisType.Create", code), ("AnalysisType.Update", null)], audit.Select(e => (e.Action, e.Details)));
        Assert.All(audit, e => Assert.Equal(AdminId, e.EmployeeId));
    }

    [Fact]
    public async Task Two_parallel_CreateType_with_the_same_code_exactly_one_succeeds_and_the_other_is_a_Conflict()
    {
        var code = TestPatientPortal.NewCode();

        // Both callers find no type with the code before either saves: only the unique index decides.
        using var barrier = new Barrier(2);
        var a = ServiceWithBarrier(barrier);
        var b = ServiceWithBarrier(barrier);

        var outcomes = await Task.WhenAll(
            Task.Run(() => Capture(() => a.CreateType(code, "A", "D", "Blood", 30))),
            Task.Run(() => Capture(() => b.CreateType(code, "B", "D", "Blood", 30))));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConflictException);
        await using var check = _db.NewContext();
        Assert.Equal(1, await check.Set<AnalysisType>().CountAsync(t => t.Code == code));
        Assert.Equal(1, await check.Set<AuditEntry>().CountAsync(e => e.Action == "AnalysisType.Create" && e.Details == code));
    }

    private AnalysisTypeService ServiceWithBarrier(Barrier barrier)
    {
        var sp = _services.CreateScope().ServiceProvider;
        return ActivatorUtilities.CreateInstance<AnalysisTypeService>(sp,
            new BarrierTypes(sp.GetRequiredService<IAnalysisTypeRepository>(), barrier));
    }

    /// <summary>The real repository; after the duplicate check it waits for the other caller.</summary>
    private sealed class BarrierTypes(IAnalysisTypeRepository inner, Barrier barrier) : IAnalysisTypeRepository
    {
        public Task<AnalysisType?> GetById(int id) => inner.GetById(id);

        public Task<IReadOnlyList<AnalysisType>> GetByIds(IEnumerable<int> ids) => inner.GetByIds(ids);

        public async Task<AnalysisType?> GetByCode(string code)
        {
            var found = await inner.GetByCode(code);
            if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("The other caller did not reach the duplicate check.");
            }

            return found;
        }

        public Task<IReadOnlyList<AnalysisType>> List() => inner.List();

        public Task Add(AnalysisType analysisType) => inner.Add(analysisType);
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
