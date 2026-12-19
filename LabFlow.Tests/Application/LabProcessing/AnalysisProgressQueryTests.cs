using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Application.LabProcessing.TestProcesses;

namespace LabFlow.Tests.Application.LabProcessing;

public class AnalysisProgressQueryTests
{
    private readonly FakeAnalysisProcessRepository _processes = new(new Journal());
    private readonly IAnalysisProgressQuery _query;

    public AnalysisProgressQueryTests()
    {
        // The implementation is internal: resolve it as Patient Portal would, through the registration.
        var services = new ServiceCollection();
        services.AddSingleton<IAnalysisProcessRepository>(_processes);
        services.AddLabProcessingApplication();
        _query = services.BuildServiceProvider().GetRequiredService<IAnalysisProgressQuery>();
    }

    private AnalysisProcess Seed(ProcessStage stage, int requestedAnalysisId, int processId) =>
        _processes.Seed(At(stage, requestedAnalysisId), processId);

    [Theory]
    [InlineData(ProcessStage.Assigned, ProcessingProgress.Assigned)]
    [InlineData(ProcessStage.Processing, ProcessingProgress.Processing)]
    [InlineData(ProcessStage.ResultEntered, ProcessingProgress.ResultEntered)]
    [InlineData(ProcessStage.ResultRejected, ProcessingProgress.ResultRejected)]
    public async Task Progress_follows_the_newest_process_and_has_no_ChangedAt(ProcessStage stage, ProcessingProgress expected)
    {
        Seed(stage, requestedAnalysisId: 11, processId: 70);

        Assert.Equal([new ProgressItem(11, expected, null)], await _query.GetProgress([11]));
    }

    [Fact]
    public async Task A_validated_result_is_ResultValidated_with_the_validation_time_as_ChangedAt()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70);

        Assert.Equal([new ProgressItem(11, ProcessingProgress.ResultValidated, ReviewedAt)], await _query.GetProgress([11]));
    }

    [Fact]
    public async Task An_analysis_without_a_process_is_NoProcess()
    {
        Assert.Equal([new ProgressItem(11, ProcessingProgress.NoProcess, null)], await _query.GetProgress([11]));
    }

    [Fact]
    public async Task An_analysis_with_only_cancelled_processes_is_NoProcess()
    {
        Seed(ProcessStage.Cancelled, requestedAnalysisId: 11, processId: 70);

        Assert.Equal([new ProgressItem(11, ProcessingProgress.NoProcess, null)], await _query.GetProgress([11]));
    }

    [Fact]
    public async Task A_cancelled_newer_process_is_ignored_and_the_one_before_it_decides()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70);
        Seed(ProcessStage.Cancelled, requestedAnalysisId: 11, processId: 71);

        Assert.Equal([new ProgressItem(11, ProcessingProgress.ResultValidated, ReviewedAt)], await _query.GetProgress([11]));
    }

    [Fact]
    public async Task A_newer_process_replaces_an_older_validated_one()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70);
        Seed(ProcessStage.Assigned, requestedAnalysisId: 11, processId: 71);

        Assert.Equal([new ProgressItem(11, ProcessingProgress.Assigned, null)], await _query.GetProgress([11]));
    }

    [Fact]
    public async Task GetProgress_returns_one_item_per_distinct_id_ordered_by_id_with_one_repository_call()
    {
        Seed(ProcessStage.Processing, requestedAnalysisId: 13, processId: 70);
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 71);
        Seed(ProcessStage.ResultEntered, requestedAnalysisId: 14, processId: 72);
        Seed(ProcessStage.ResultRejected, requestedAnalysisId: 15, processId: 73);
        Seed(ProcessStage.Assigned, requestedAnalysisId: 16, processId: 74);

        var items = await _query.GetProgress([16, 13, 11, 12, 13, 15, 14]);

        Assert.Equal(
            [
                new(11, ProcessingProgress.ResultValidated, ReviewedAt),
                new(12, ProcessingProgress.NoProcess, null),
                new(13, ProcessingProgress.Processing, null),
                new(14, ProcessingProgress.ResultEntered, null),
                new(15, ProcessingProgress.ResultRejected, null),
                new(16, ProcessingProgress.Assigned, null)
            ],
            items);
        Assert.Single(_processes.NewestActiveCalls);
    }

    [Fact]
    public async Task GetProgress_of_an_empty_list_is_empty()
    {
        Assert.Empty(await _query.GetProgress([]));
        Assert.Empty(_processes.NewestActiveCalls);
    }

    [Fact]
    public async Task GetProgress_of_null_throws_ArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _query.GetProgress(null!));
    }

    [Fact]
    public async Task A_completed_process_without_a_result_is_an_InvalidOperationException()
    {
        // Impossible through the domain: forced with reflection to check the guard.
        var process = Seed(ProcessStage.Assigned, requestedAnalysisId: 11, processId: 70);
        typeof(AnalysisProcess).GetProperty(nameof(AnalysisProcess.Status))!.SetValue(process, ProcessStatus.Completed);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _query.GetProgress([11]));

        Assert.Contains("no result", ex.Message);
    }
}
