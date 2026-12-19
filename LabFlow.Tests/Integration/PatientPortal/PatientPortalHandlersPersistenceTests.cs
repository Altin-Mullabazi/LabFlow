using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.Shared;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.PatientPortal;

/// <summary>
/// The Patient Portal handlers run by the real <see cref="InProcessEventPublisher"/> on PostgreSQL: real repositories
/// and <see cref="EfUnitOfWork"/> in a new scope per attempt, with the Lab Processing progress faked.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class PatientPortalHandlersPersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;
    private readonly ScriptedProgressQuery _progress = new();
    private readonly IEventPublisher _publisher;

    public PatientPortalHandlersPersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<IAnalysisProgressQuery>(_progress);
        services.AddSingleton<IEventPublisher, InProcessEventPublisher>();
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        services.AddEventHandler<SampleReceived, SampleReceivedHandler>();
        services.AddEventHandler<AnalysisStarted, AnalysisProgressHandler>();
        services.AddEventHandler<ResultValidated, AnalysisProgressHandler>();
        _publisher = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true })
            .GetRequiredService<IEventPublisher>();
    }

    [Fact]
    public async Task AnalysisStarted_moves_the_request_to_InProgress_in_the_database()
    {
        var (requestId, first, _) = await NewRequest();
        _progress.Set(first, ProcessingProgress.Processing);

        await _publisher.Publish(new AnalysisStarted(500, first, Now));

        var saved = await Load(requestId);
        Assert.Equal(RequestStatus.InProgress, saved.Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, saved.Items.Single(i => i.Id == first).Status);
        Assert.Equal(1, saved.Version);
    }

    [Fact]
    public async Task ResultValidated_of_every_analysis_completes_the_request_in_the_database()
    {
        var (requestId, first, second) = await NewRequest();
        _progress.Set(first, ProcessingProgress.ResultValidated, Now);
        _progress.Set(second, ProcessingProgress.ResultValidated, Now);

        await _publisher.Publish(new ResultValidated(9000, 500, second, Now));

        Assert.Equal(RequestStatus.Completed, (await Load(requestId)).Status);
    }

    [Fact]
    public async Task SampleReceived_marks_the_matching_analysis_in_the_database_and_a_replay_changes_nothing()
    {
        var (requestId, first, second) = await NewRequest();
        var patientId = (await Load(requestId)).PatientId;
        var received = new SampleReceived(5, patientId, "blood", Now, Now.AddHours(1));

        await _publisher.Publish(received);
        var afterFirst = await Load(requestId);
        await _publisher.Publish(received);
        var afterReplay = await Load(requestId);

        // Both test analysis types need "Blood".
        Assert.All(afterFirst.Items, i => Assert.Equal(RequestedAnalysisStatus.SampleReceived, i.Status));
        Assert.Equal(1, afterFirst.Version);
        Assert.Equal(afterFirst.Version, afterReplay.Version); // no UPDATE on the replay
        Assert.Equal([first, second], afterReplay.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task A_concurrent_change_between_load_and_save_is_retried_by_the_publisher_to_the_right_final_state()
    {
        var (requestId, first, second) = await NewRequest();
        _progress.Set(first, ProcessingProgress.Processing);

        // On the first read of the progress (after the handler loaded the request at version 0), another writer
        // changes the same request: its sample for the second analysis arrives. The handler's save must then fail
        // with a ConcurrencyException and the publisher must retry from fresh state.
        _progress.BeforeFirstRead = async () =>
        {
            await using var ctx = _db.NewContext();
            var other = await ctx.Set<AnalysisRequest>().Include(r => r.Items).SingleAsync(r => r.Id == requestId);
            other.MarkSampleReceived([other.Items.Single(i => i.Id == second).AnalysisTypeId]);
            await UnitOfWork(ctx).SaveChanges();
        };

        await _publisher.Publish(new AnalysisStarted(500, first, Now));

        Assert.Equal(2, _progress.Reads); // the first attempt conflicted, the second one saved
        var saved = await Load(requestId);
        Assert.Equal(RequestStatus.InProgress, saved.Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, saved.Items.Single(i => i.Id == first).Status);
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, saved.Items.Single(i => i.Id == second).Status);
        Assert.Equal(2, saved.Version); // one bump for the other writer, one for the handler
    }

    /// <summary>A registered request of a new patient with two analyses whose types need a Blood sample.</summary>
    private async Task<(int RequestId, int First, int Second)> NewRequest()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var a = await TestPatientPortal.CreateAnalysisType(_db);
        var b = await TestPatientPortal.CreateAnalysisType(_db);
        var request = AnalysisRequest.Create(patientId, Now.AddDays(-1), "", [(a, Priority.Routine), (b, Priority.Routine)]);
        await using var ctx = _db.NewContext();
        ctx.Add(request);
        await UnitOfWork(ctx).SaveChanges();
        var ids = request.Items.Select(i => i.Id).Order().ToList();
        return (request.Id, ids[0], ids[1]);
    }

    private async Task<AnalysisRequest> Load(int requestId)
    {
        await using var ctx = _db.NewContext();
        return await ctx.Set<AnalysisRequest>().AsNoTracking()
            .Include(r => r.Items.OrderBy(i => i.Id))
            .SingleAsync(r => r.Id == requestId);
    }

    /// <summary>Progress set by the test; ids not set are NoProcess. Can run an action before its first read.</summary>
    private sealed class ScriptedProgressQuery : IAnalysisProgressQuery
    {
        private readonly Dictionary<int, ProgressItem> _items = [];

        public Func<Task>? BeforeFirstRead { get; set; }

        public int Reads { get; private set; }

        public void Set(int id, ProcessingProgress progress, DateTime? changedAt = null) =>
            _items[id] = new ProgressItem(id, progress, changedAt);

        public async Task<IReadOnlyList<ProgressItem>> GetProgress(IReadOnlyCollection<int> ids)
        {
            Reads++;
            if (Reads == 1 && BeforeFirstRead is { } action)
            {
                await action();
            }

            return ids.Distinct().Order()
                .Select(id => _items.GetValueOrDefault(id) ?? new ProgressItem(id, ProcessingProgress.NoProcess, null))
                .ToList();
        }
    }
}
