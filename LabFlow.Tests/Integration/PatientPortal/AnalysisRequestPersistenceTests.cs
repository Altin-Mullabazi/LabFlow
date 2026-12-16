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

/// <summary>The AnalysisRequest aggregate, its requested_analysis items and its repository on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisRequestPersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public AnalysisRequestPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task A_request_is_saved_and_read_back_with_its_items()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var cbc = await TestPatientPortal.CreateAnalysisType(_db);
        var glucose = await TestPatientPortal.CreateAnalysisType(_db);
        var request = AnalysisRequest.Create(patientId, Now, null, [(cbc, Priority.Routine), (glucose, Priority.Urgent)]);
        await Save(request);

        using var read = Scope();
        var loaded = await Repository(read).GetById(request.Id);

        Assert.NotNull(loaded);
        Assert.Equal(patientId, loaded.PatientId);
        Assert.Equal(Now, loaded.RequestDate);
        Assert.Equal(DateTimeKind.Utc, loaded.RequestDate.Kind);
        Assert.Equal(RequestStatus.Registered, loaded.Status);
        Assert.Equal("", loaded.ClinicalNotes);
        Assert.Equal(0, loaded.Version);
        Assert.Collection(loaded.Items,
            i =>
            {
                Assert.True(i.Id > 0);
                Assert.Equal(request.Id, i.AnalysisRequestId);
                Assert.Equal(cbc, i.AnalysisTypeId);
                Assert.Equal(Priority.Routine, i.Priority);
                Assert.Equal(RequestedAnalysisStatus.Requested, i.Status);
                Assert.Null(i.ReopenedAt);
            },
            i =>
            {
                Assert.Equal(glucose, i.AnalysisTypeId);
                Assert.Equal(Priority.Urgent, i.Priority);
            });
        Assert.Equal(request.Items.Select(i => i.Id), loaded.ActiveItemIds);
        Assert.Null(await Repository(read).GetById(int.MaxValue));
    }

    [Fact]
    public async Task GetByRequestedAnalysisId_returns_the_whole_request_that_contains_the_item()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var a = await TestPatientPortal.CreateAnalysisType(_db);
        var b = await TestPatientPortal.CreateAnalysisType(_db);
        var request = AnalysisRequest.Create(patientId, Now, "", [(a, Priority.Routine), (b, Priority.Routine)]);
        await Save(request);

        using var read = Scope();
        var found = await Repository(read).GetByRequestedAnalysisId(request.Items[1].Id);

        Assert.NotNull(found);
        Assert.Equal(request.Id, found.Id);
        Assert.Equal(2, found.Items.Count);
        Assert.Null(await Repository(read).GetByRequestedAnalysisId(int.MaxValue));
    }

    [Fact]
    public async Task FindOpenForPatient_returns_the_open_requests_since_the_given_date_newest_first()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var otherPatientId = await TestPatientPortal.CreatePatient(_db);
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        var since = Now.AddDays(-7);

        var older = await SaveNew(patientId, typeId, since.AddDays(-1));
        var atSince = await SaveNew(patientId, typeId, since);
        var inProgress = await SaveNew(patientId, typeId, Now, r => r.ApplyProgress(FirstItem(r, AnalysisProgress.Processing)));
        var completed = await SaveNew(patientId, typeId, Now, r => r.ApplyProgress(FirstItem(r, AnalysisProgress.ResultValidated)));
        var cancelled = await SaveNew(patientId, typeId, Now, r => r.Cancel());
        var newest = await SaveNew(patientId, typeId, Now.AddHours(1));
        await SaveNew(otherPatientId, typeId, Now);

        using var read = Scope();
        var open = await Repository(read).FindOpenForPatient(patientId, since);

        Assert.Equal([newest, inProgress, atSince], open.Select(r => r.Id));
        Assert.All(open, r => Assert.Single(r.Items));
        Assert.DoesNotContain(older, open.Select(r => r.Id));
        Assert.DoesNotContain(completed, open.Select(r => r.Id));
        Assert.DoesNotContain(cancelled, open.Select(r => r.Id));
    }

    [Fact]
    public async Task ListByPatient_pages_the_requests_newest_first_then_by_id()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);

        var oldest = await SaveNew(patientId, typeId, Now.AddDays(-2));
        var sameTimeFirst = await SaveNew(patientId, typeId, Now);
        var sameTimeSecond = await SaveNew(patientId, typeId, Now);
        var newest = await SaveNew(patientId, typeId, Now.AddDays(1), r => r.Cancel());
        await SaveNew(await TestPatientPortal.CreatePatient(_db), typeId, Now);

        using var read = Scope();
        var repository = Repository(read);

        Assert.Equal([newest, sameTimeFirst, sameTimeSecond, oldest], (await repository.ListByPatient(patientId, false, 1, 10)).Select(r => r.Id));
        Assert.Equal([newest, sameTimeFirst], (await repository.ListByPatient(patientId, false, 1, 2)).Select(r => r.Id));
        Assert.Equal([sameTimeSecond, oldest], (await repository.ListByPatient(patientId, false, 2, 2)).Select(r => r.Id));
        Assert.Empty(await repository.ListByPatient(patientId, false, 3, 2));
        Assert.Equal([sameTimeFirst, sameTimeSecond, oldest], (await repository.ListByPatient(patientId, true, 1, 10)).Select(r => r.Id));
        Assert.All(await repository.ListByPatient(patientId, false, 1, 10), r => Assert.Single(r.Items));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.ListByPatient(patientId, false, 0, 10));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.ListByPatient(patientId, false, 1, 0));
    }

    [Fact]
    public async Task ExistsForAnalysisType_is_true_only_for_types_used_by_a_request()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var used = await TestPatientPortal.CreateAnalysisType(_db);
        var unused = await TestPatientPortal.CreateAnalysisType(_db);
        await SaveNew(patientId, used, Now, r => r.Cancel());

        using var read = Scope();

        Assert.True(await Repository(read).ExistsForAnalysisType(used));
        Assert.False(await Repository(read).ExistsForAnalysisType(unused));
    }

    [Fact]
    public async Task Changing_only_an_item_increments_the_request_version()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        var id = await SaveNew(patientId, typeId, Now);

        using (var scope = Scope())
        {
            var loaded = (await Repository(scope).GetById(id))!;
            loaded.MarkSampleReceived([typeId]);
            Assert.Equal(RequestStatus.Registered, loaded.Status); // the root itself does not change
            await UnitOfWork(Context(scope)).SaveChanges();
        }

        using var read = Scope();
        var saved = (await Repository(read).GetById(id))!;
        Assert.Equal(1, saved.Version);
        Assert.Equal(RequestStatus.Registered, saved.Status);
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, saved.Items.Single().Status);
    }

    [Fact]
    public async Task Reopen_is_saved_with_the_reopening_time_and_increments_the_version()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);
        var id = await SaveNew(patientId, typeId, Now, r => r.ApplyProgress(FirstItem(r, AnalysisProgress.ResultValidated)));
        var reopenedAt = Now.AddHours(3);

        using (var scope = Scope())
        {
            var loaded = (await Repository(scope).GetById(id))!;
            Assert.Equal(RequestStatus.Completed, loaded.Status);
            loaded.Reopen(loaded.Items[0].Id, reopenedAt);
            await UnitOfWork(Context(scope)).SaveChanges();
        }

        using var read = Scope();
        var saved = (await Repository(read).GetById(id))!;
        Assert.Equal(RequestStatus.InProgress, saved.Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, saved.Items[0].Status);
        Assert.Equal(reopenedAt, saved.Items[0].ReopenedAt);
        Assert.Equal(2, saved.Version); // 1 after completing, 2 after reopening
    }

    [Fact]
    public async Task An_unknown_patient_is_a_conflict()
    {
        var typeId = await TestPatientPortal.CreateAnalysisType(_db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(AnalysisRequest.Create(int.MaxValue, Now, "", [(typeId, Priority.Routine)])));
    }

    [Fact]
    public async Task An_unknown_analysis_type_is_a_conflict()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            Save(AnalysisRequest.Create(patientId, Now, "", [(int.MaxValue, Priority.Routine)])));
    }

    private async Task<int> SaveNew(int patientId, int typeId, DateTime requestDate, Action<AnalysisRequest>? change = null)
    {
        var request = AnalysisRequest.Create(patientId, requestDate, "", [(typeId, Priority.Routine)]);
        await Save(request);

        if (change is not null)
        {
            using var scope = Scope();
            var loaded = (await Repository(scope).GetById(request.Id))!;
            change(loaded);
            await UnitOfWork(Context(scope)).SaveChanges();
        }

        return request.Id;
    }

    private static Dictionary<int, ProgressInfo> FirstItem(AnalysisRequest request, AnalysisProgress progress) =>
        new() { [request.Items[0].Id] = new ProgressInfo(progress, Now) };

    private async Task Save(AnalysisRequest request)
    {
        using var scope = Scope();
        await Repository(scope).Add(request);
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

    private static IAnalysisRequestRepository Repository(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IAnalysisRequestRepository>();
}
