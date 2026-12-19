using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.LabProcessing.Queries;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Application.LabProcessing.TestProcesses;

namespace LabFlow.Tests.Application.LabProcessing;

public class ResultQueryTests
{
    private readonly FakeAnalysisProcessRepository _processes = new(new Journal());
    private readonly IResultQuery _query;

    public ResultQueryTests()
    {
        // The implementation is internal: resolve it as Patient Portal would, through the registration.
        var services = new ServiceCollection();
        services.AddSingleton<IAnalysisProcessRepository>(_processes);
        services.AddLabProcessingApplication();
        _query = services.BuildServiceProvider().GetRequiredService<IResultQuery>();
    }

    private void Seed(ProcessStage stage, int requestedAnalysisId, int processId, int? resultId = null) =>
        _processes.Seed(At(stage, requestedAnalysisId), processId, resultId);

    private static ResultInfo Info(int resultId, int requestedAnalysisId, int processId) =>
        new(resultId, requestedAnalysisId, processId, "5.4", "mmol/L", "3.9-5.6", "Normal", ReviewedAt);

    // GetValidatedResults

    [Fact]
    public async Task GetValidatedResults_returns_the_result_when_the_newest_process_is_validated()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70, resultId: 900);

        var results = await _query.GetValidatedResults([11]);

        Assert.Equal(Info(900, 11, 70), Assert.Single(results).Value);
        Assert.Equal(11, Assert.Single(results).Key);
    }

    [Theory]
    [InlineData(ProcessStage.Assigned)]
    [InlineData(ProcessStage.Processing)]
    [InlineData(ProcessStage.ResultEntered)]
    [InlineData(ProcessStage.ResultRejected)]
    public async Task GetValidatedResults_leaves_out_an_analysis_whose_newest_process_is_not_validated(ProcessStage stage)
    {
        Seed(stage, requestedAnalysisId: 11, processId: 70);

        Assert.Empty(await _query.GetValidatedResults([11]));
    }

    [Theory]
    [InlineData(ProcessStage.Assigned)]
    [InlineData(ProcessStage.Processing)]
    [InlineData(ProcessStage.ResultEntered)]
    [InlineData(ProcessStage.ResultRejected)]
    public async Task An_older_validated_result_replaced_by_a_newer_process_is_returned_only_by_GetResults(ProcessStage newer)
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70, resultId: 900);
        Seed(newer, requestedAnalysisId: 11, processId: 71, resultId: 901);

        Assert.Empty(await _query.GetValidatedResults([11]));
        Assert.Equal([Info(900, 11, 70)], await _query.GetResults([900]));
    }

    [Fact]
    public async Task A_cancelled_process_is_ignored_and_the_one_before_it_counts_as_newest()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70, resultId: 900);
        Seed(ProcessStage.Cancelled, requestedAnalysisId: 11, processId: 71);

        var results = await _query.GetValidatedResults([11]);

        Assert.Equal(Info(900, 11, 70), results[11]);
    }

    [Fact]
    public async Task GetValidatedResults_for_several_analyses_uses_one_repository_call()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 11, processId: 70, resultId: 900);
        Seed(ProcessStage.ResultEntered, requestedAnalysisId: 12, processId: 71);
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 13, processId: 72, resultId: 902);

        var results = await _query.GetValidatedResults([11, 12, 13, 14]);

        Assert.Equal([11, 13], results.Keys.Order());
        Assert.Equal(Info(902, 13, 72), results[13]);
        Assert.Single(_processes.NewestActiveCalls);
    }

    [Fact]
    public async Task GetValidatedResults_of_an_empty_list_is_empty_without_a_repository_call()
    {
        Assert.Empty(await _query.GetValidatedResults([]));
        Assert.Empty(_processes.NewestActiveCalls);
    }

    [Fact]
    public async Task GetValidatedResults_of_null_throws_ArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _query.GetValidatedResults(null!));
    }

    // GetResults

    [Fact]
    public async Task GetResults_returns_only_validated_results_ordered_by_result_id()
    {
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 13, processId: 70, resultId: 905);
        Seed(ProcessStage.ResultEntered, requestedAnalysisId: 11, processId: 71, resultId: 901);
        Seed(ProcessStage.ResultRejected, requestedAnalysisId: 12, processId: 72, resultId: 902);
        Seed(ProcessStage.ResultValidated, requestedAnalysisId: 14, processId: 73, resultId: 903);

        var results = await _query.GetResults([905, 901, 902, 903, 999]);

        Assert.Equal([Info(903, 14, 73), Info(905, 13, 70)], results);
        Assert.Single(_processes.ResultIdCalls);
    }

    [Fact]
    public async Task GetResults_of_an_empty_list_is_empty()
    {
        Assert.Empty(await _query.GetResults([]));
        Assert.Empty(_processes.ResultIdCalls);
    }

    [Fact]
    public async Task GetResults_of_null_throws_ArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _query.GetResults(null!));
    }
}
