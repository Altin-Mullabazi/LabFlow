using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.PatientPortal;

public class AnalysisRequestTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);

    // Ids of the requested analyses, set by NewRequest (the database sets them in production).
    private const int A = 101;
    private const int B = 102;
    private const int C = 103;

    // Analysis type ids of A, B and C.
    private const int TypeA = 11;
    private const int TypeB = 12;
    private const int TypeC = 13;

    // ---- Create ----

    [Fact]
    public void Create_registers_the_request_with_every_analysis_requested()
    {
        var request = AnalysisRequest.Create(7, Now, " fasting ", [(TypeA, Priority.Routine), (TypeB, Priority.Urgent)]);

        Assert.Equal(7, request.PatientId);
        Assert.Equal(Now, request.RequestDate);
        Assert.Equal(RequestStatus.Registered, request.Status);
        Assert.Equal(" fasting ", request.ClinicalNotes);
        Assert.Equal(0, request.Version);
        Assert.Collection(request.Items,
            i =>
            {
                Assert.Equal(TypeA, i.AnalysisTypeId);
                Assert.Equal(Priority.Routine, i.Priority);
                Assert.Equal(RequestedAnalysisStatus.Requested, i.Status);
                Assert.Null(i.ReopenedAt);
            },
            i =>
            {
                Assert.Equal(TypeB, i.AnalysisTypeId);
                Assert.Equal(Priority.Urgent, i.Priority);
                Assert.Equal(RequestedAnalysisStatus.Requested, i.Status);
            });
    }

    [Fact]
    public void Create_turns_null_clinical_notes_into_an_empty_string()
    {
        var request = AnalysisRequest.Create(7, Now, null, [(TypeA, Priority.Routine)]);

        Assert.Equal("", request.ClinicalNotes);
    }

    [Fact]
    public void Create_requires_at_least_one_analysis()
    {
        Assert.Throws<DomainException>(() => AnalysisRequest.Create(7, Now, "", []));
        Assert.Throws<DomainException>(() => AnalysisRequest.Create(7, Now, "", null!));
    }

    [Fact]
    public void Create_rejects_an_unknown_priority()
    {
        Assert.Throws<DomainException>(() =>
            AnalysisRequest.Create(7, Now, "", [(TypeA, Priority.Routine), (TypeB, (Priority)99)]));
    }

    [Fact]
    public void Items_cannot_be_changed_from_outside()
    {
        var request = NewRequest();

        Assert.False(request.Items is List<RequestedAnalysis>);
        Assert.Null(typeof(RequestedAnalysis).GetProperty(nameof(RequestedAnalysis.Status))!.GetSetMethod());
        Assert.Empty(typeof(RequestedAnalysis).GetConstructors());
    }

    // ---- Cancel ----

    [Fact]
    public void Cancel_cancels_a_registered_request_and_all_its_analyses()
    {
        var request = NewRequest();

        request.Cancel();

        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Cancelled, i.Status));
        Assert.Empty(request.ActiveItemIds);
    }

    [Fact]
    public void Cancel_of_an_in_progress_request_keeps_the_completed_analyses()
    {
        var request = NewRequest();
        request.MarkSampleReceived([TypeB]);
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now), (C, AnalysisProgress.Processing, Now)));
        Assert.Equal(RequestStatus.InProgress, request.Status);

        request.Cancel();

        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
        Assert.Equal(RequestedAnalysisStatus.Cancelled, ItemOf(request, B).Status);
        Assert.Equal(RequestedAnalysisStatus.Cancelled, ItemOf(request, C).Status);
    }

    [Fact]
    public void A_completed_request_cannot_be_cancelled()
    {
        var request = CompletedRequest();

        Assert.Throws<DomainException>(request.Cancel);
        Assert.Equal(RequestStatus.Completed, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Completed, i.Status));
    }

    [Fact]
    public void A_cancelled_request_cannot_be_cancelled_again()
    {
        var request = NewRequest();
        request.Cancel();

        Assert.Throws<DomainException>(request.Cancel);
    }

    // ---- CancelItem ----

    [Fact]
    public void CancelItem_cancels_one_analysis_and_leaves_the_request_registered()
    {
        var request = NewRequest();

        request.CancelItem(B);

        Assert.Equal(RequestedAnalysisStatus.Cancelled, ItemOf(request, B).Status);
        Assert.Equal(RequestStatus.Registered, request.Status);
        Assert.Equal([A, C], request.ActiveItemIds);
    }

    [Fact]
    public void Cancelling_the_last_active_analysis_cancels_the_request()
    {
        var request = NewRequest();

        request.CancelItem(A);
        request.CancelItem(B);
        request.CancelItem(C);

        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.Empty(request.ActiveItemIds);
    }

    [Fact]
    public void Cancelling_the_only_unfinished_analysis_completes_the_request()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now), (B, AnalysisProgress.ResultValidated, Now)));
        Assert.Equal(RequestStatus.InProgress, request.Status);

        request.CancelItem(C);

        Assert.Equal(RequestStatus.Completed, request.Status);
        Assert.Equal([A, B], request.ActiveItemIds);
    }

    [Fact]
    public void CancelItem_rejects_an_unknown_analysis()
    {
        var request = NewRequest();

        Assert.Throws<DomainException>(() => request.CancelItem(999));
    }

    [Fact]
    public void CancelItem_rejects_a_completed_or_cancelled_analysis()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));
        request.CancelItem(B);

        Assert.Throws<DomainException>(() => request.CancelItem(A));
        Assert.Throws<DomainException>(() => request.CancelItem(B));
        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
    }

    // ---- Reopen ----

    [Fact]
    public void Reopen_moves_a_completed_analysis_and_the_completed_request_back_to_in_progress()
    {
        var request = CompletedRequest();
        var later = Now.AddHours(2);

        request.Reopen(B, later);

        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, B).Status);
        Assert.Equal(later, ItemOf(request, B).ReopenedAt);
        Assert.Null(ItemOf(request, A).ReopenedAt);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Fact]
    public void Reopen_of_an_analysis_in_an_in_progress_request_keeps_the_request_in_progress()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));

        request.Reopen(A, Now.AddHours(1));

        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, A).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Fact]
    public void Reopen_requires_a_completed_analysis()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress((B, AnalysisProgress.Processing, Now)));
        request.CancelItem(C);

        Assert.Throws<DomainException>(() => request.Reopen(A, Now)); // Requested
        Assert.Throws<DomainException>(() => request.Reopen(B, Now)); // InProgress
        Assert.Throws<DomainException>(() => request.Reopen(C, Now)); // Cancelled
        Assert.Throws<DomainException>(() => request.Reopen(999, Now));
        Assert.All(request.Items, i => Assert.Null(i.ReopenedAt));
    }

    [Fact]
    public void An_analysis_of_a_cancelled_request_cannot_be_reopened()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));
        request.Cancel();

        Assert.Throws<DomainException>(() => request.Reopen(A, Now.AddHours(1)));
        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
        Assert.Null(ItemOf(request, A).ReopenedAt);
    }

    // ---- MarkSampleReceived ----

    [Fact]
    public void MarkSampleReceived_moves_only_requested_analyses_of_the_given_types()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress((C, AnalysisProgress.Processing, Now)));

        request.MarkSampleReceived([TypeA, TypeC, 999]);

        Assert.Equal(RequestedAnalysisStatus.SampleReceived, ItemOf(request, A).Status);
        Assert.Equal(RequestedAnalysisStatus.Requested, ItemOf(request, B).Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, C).Status);
    }

    [Fact]
    public void MarkSampleReceived_is_idempotent()
    {
        var request = NewRequest();

        request.MarkSampleReceived([TypeA]);
        request.MarkSampleReceived([TypeA]);

        Assert.Equal(RequestedAnalysisStatus.SampleReceived, ItemOf(request, A).Status);
        Assert.Equal(RequestStatus.Registered, request.Status);
    }

    [Fact]
    public void MarkSampleReceived_does_not_touch_cancelled_analyses()
    {
        var request = NewRequest();
        request.CancelItem(A);

        request.MarkSampleReceived([TypeA, TypeB]);

        Assert.Equal(RequestedAnalysisStatus.Cancelled, ItemOf(request, A).Status);
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, ItemOf(request, B).Status);
    }

    // ---- ApplyProgress ----

    [Theory]
    [InlineData(AnalysisProgress.Processing)]
    [InlineData(AnalysisProgress.ResultEntered)]
    [InlineData(AnalysisProgress.ResultRejected)]
    public void Work_in_progress_moves_the_analysis_and_a_registered_request_to_in_progress(AnalysisProgress progress)
    {
        var request = NewRequest();
        request.MarkSampleReceived([TypeA]);

        request.ApplyProgress(Progress((A, progress, Now)));

        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, A).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Theory]
    [InlineData(AnalysisProgress.NoProcess)]
    [InlineData(AnalysisProgress.Assigned)]
    public void NoProcess_and_Assigned_change_nothing(AnalysisProgress progress)
    {
        var request = NewRequest();
        request.MarkSampleReceived([TypeA]);

        request.ApplyProgress(Progress((A, progress, Now), (B, progress, null)));

        Assert.Equal(RequestedAnalysisStatus.SampleReceived, ItemOf(request, A).Status);
        Assert.Equal(RequestedAnalysisStatus.Requested, ItemOf(request, B).Status);
        Assert.Equal(RequestStatus.Registered, request.Status);
    }

    [Fact]
    public void A_validated_result_completes_the_analysis_and_the_last_one_completes_the_request()
    {
        var request = NewRequest();

        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));
        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);

        request.ApplyProgress(Progress((B, AnalysisProgress.ResultValidated, Now), (C, AnalysisProgress.ResultValidated, Now)));
        Assert.Equal(RequestStatus.Completed, request.Status);
    }

    [Theory]
    [InlineData(AnalysisProgress.Processing)]
    [InlineData(AnalysisProgress.ResultEntered)]
    [InlineData(AnalysisProgress.ResultRejected)]
    [InlineData(AnalysisProgress.NoProcess)]
    public void A_completed_analysis_is_not_moved_back_by_a_later_report(AnalysisProgress progress)
    {
        var request = CompletedRequest();

        request.ApplyProgress(Progress((A, progress, Now.AddHours(1))));

        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
        Assert.Equal(RequestStatus.Completed, request.Status);
    }

    [Fact]
    public void After_Reopen_an_old_validated_result_does_not_complete_the_analysis()
    {
        var request = CompletedRequest();
        var reopenedAt = Now.AddHours(2);
        request.Reopen(A, reopenedAt);

        // The same validation as before the reopening, and one exactly at the reopening time.
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));
        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, A).Status);
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, reopenedAt)));
        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, A).Status);
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, null)));
        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, A).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Fact]
    public void After_Reopen_a_newer_validated_result_completes_the_analysis_and_the_request_again()
    {
        var request = CompletedRequest();
        var reopenedAt = Now.AddHours(2);
        request.Reopen(A, reopenedAt);

        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, reopenedAt.AddMinutes(1))));

        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
        Assert.Equal(reopenedAt, ItemOf(request, A).ReopenedAt);
        Assert.Equal(RequestStatus.Completed, request.Status);
    }

    [Fact]
    public void A_cancelled_request_is_not_brought_back_by_progress()
    {
        var request = NewRequest();
        request.Cancel();

        request.ApplyProgress(Progress(
            (A, AnalysisProgress.ResultValidated, Now),
            (B, AnalysisProgress.Processing, Now),
            (C, AnalysisProgress.ResultValidated, Now)));

        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Cancelled, i.Status));
    }

    [Fact]
    public void A_cancelled_analysis_is_not_brought_back_by_progress()
    {
        var request = NewRequest();
        request.CancelItem(A);

        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now), (B, AnalysisProgress.Processing, Now)));

        Assert.Equal(RequestedAnalysisStatus.Cancelled, ItemOf(request, A).Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, B).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Fact]
    public void ApplyProgress_skips_ids_of_other_requests()
    {
        var request = NewRequest();

        request.ApplyProgress(Progress((999, AnalysisProgress.ResultValidated, Now)));

        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Requested, i.Status));
        Assert.Equal(RequestStatus.Registered, request.Status);
    }

    [Fact]
    public void ApplyProgress_is_idempotent()
    {
        var request = NewRequest();
        var progress = Progress((A, AnalysisProgress.ResultValidated, Now), (B, AnalysisProgress.Processing, Now));

        request.ApplyProgress(progress);
        request.ApplyProgress(progress);

        Assert.Equal(RequestedAnalysisStatus.Completed, ItemOf(request, A).Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, ItemOf(request, B).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    // ---- ActiveItemIds ----

    [Fact]
    public void ActiveItemIds_lists_every_analysis_that_is_not_cancelled()
    {
        var request = NewRequest();
        Assert.Equal([A, B, C], request.ActiveItemIds);

        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));
        request.CancelItem(B);

        Assert.Equal([A, C], request.ActiveItemIds);
    }

    // ---- EnsureCanBeReported ----

    [Fact]
    public void EnsureCanBeReported_passes_for_a_completed_request()
    {
        var request = CompletedRequest();

        request.EnsureCanBeReported();
    }

    [Fact]
    public void A_completed_request_with_some_cancelled_analyses_can_be_reported()
    {
        var request = NewRequest();
        request.CancelItem(C);
        request.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now), (B, AnalysisProgress.ResultValidated, Now)));

        request.EnsureCanBeReported();
    }

    [Fact]
    public void A_request_that_is_not_completed_cannot_be_reported()
    {
        var registered = NewRequest();
        var inProgress = NewRequest();
        inProgress.ApplyProgress(Progress((A, AnalysisProgress.ResultValidated, Now)));
        var cancelled = NewRequest();
        cancelled.Cancel();
        var reopened = CompletedRequest();
        reopened.Reopen(A, Now.AddHours(1));

        Assert.Throws<DomainException>(registered.EnsureCanBeReported);
        Assert.Throws<DomainException>(inProgress.EnsureCanBeReported);
        Assert.Throws<DomainException>(cancelled.EnsureCanBeReported);
        Assert.Throws<DomainException>(reopened.EnsureCanBeReported);
    }

    // ---- helpers ----

    /// <summary>A registered request with three analyses whose ids are <see cref="A"/>, <see cref="B"/>, <see cref="C"/>.</summary>
    private static AnalysisRequest NewRequest()
    {
        var request = AnalysisRequest.Create(7, Now, "notes",
            [(TypeA, Priority.Routine), (TypeB, Priority.Routine), (TypeC, Priority.Urgent)]);
        SetId(request.Items[0], A);
        SetId(request.Items[1], B);
        SetId(request.Items[2], C);
        return request;
    }

    private static AnalysisRequest CompletedRequest()
    {
        var request = NewRequest();
        request.ApplyProgress(Progress(
            (A, AnalysisProgress.ResultValidated, Now),
            (B, AnalysisProgress.ResultValidated, Now),
            (C, AnalysisProgress.ResultValidated, Now)));
        Assert.Equal(RequestStatus.Completed, request.Status);
        return request;
    }

    // The id is set by the database; the domain has no public setter for it.
    private static void SetId(RequestedAnalysis item, int id) =>
        typeof(RequestedAnalysis).GetProperty(nameof(RequestedAnalysis.Id))!.SetValue(item, id);

    private static RequestedAnalysis ItemOf(AnalysisRequest request, int id) => request.Items.Single(i => i.Id == id);

    private static Dictionary<int, ProgressInfo> Progress(params (int Id, AnalysisProgress Progress, DateTime? ChangedAt)[] entries) =>
        entries.ToDictionary(e => e.Id, e => new ProgressInfo(e.Progress, e.ChangedAt));
}
