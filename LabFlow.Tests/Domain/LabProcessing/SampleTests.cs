using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.LabProcessing;

public class SampleTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Collected = Now.AddHours(-1);

    private static Sample NewSample() => Sample.Collect(5, " Blood ", Collected, 7, " BC-0001 ", Now);

    /// <summary>A sample brought to the given status through the allowed transitions.</summary>
    private static Sample InStatus(SampleStatus status)
    {
        var sample = NewSample();
        switch (status)
        {
            case SampleStatus.Collected:
                break;
            case SampleStatus.Received:
                sample.Receive(Now);
                break;
            case SampleStatus.Processing:
                sample.Receive(Now);
                sample.MarkProcessing();
                break;
            case SampleStatus.Completed:
                sample.Receive(Now);
                sample.MarkProcessing();
                sample.Complete(hasOpenProcesses: false);
                break;
            case SampleStatus.Cancelled:
                sample.Cancel();
                break;
        }

        sample.ClearEvents();
        Assert.Equal(status, sample.Status);
        return sample;
    }

    public static TheoryData<SampleStatus> AllStatuses => new(Enum.GetValues<SampleStatus>());

    // Collect

    [Fact]
    public void Collect_creates_a_collected_sample_with_trimmed_values()
    {
        var sample = NewSample();

        Assert.Equal(5, sample.PatientId);
        Assert.Equal("Blood", sample.SampleType);
        Assert.Equal(Collected, sample.CollectionDate);
        Assert.Equal(7, sample.CollectedByEmployeeId);
        Assert.Equal("BC-0001", sample.Barcode);
        Assert.Equal(SampleStatus.Collected, sample.Status);
        Assert.Equal(0, sample.Version);
        Assert.Empty(sample.DomainEvents);
    }

    [Fact]
    public void Collect_accepts_a_collection_date_equal_to_now()
    {
        Assert.Equal(Now, Sample.Collect(5, "Blood", Now, 7, "BC-1", Now).CollectionDate);
    }

    [Theory]
    [InlineData(0, 7)]
    [InlineData(-1, 7)]
    [InlineData(5, 0)]
    [InlineData(5, -3)]
    public void Collect_rejects_ids_that_are_not_positive(int patientId, int employeeId)
    {
        Assert.Throws<DomainException>(() => Sample.Collect(patientId, "Blood", Collected, employeeId, "BC-1", Now));
    }

    [Theory]
    [InlineData("", "BC-1")]
    [InlineData("   ", "BC-1")]
    [InlineData(null, "BC-1")]
    [InlineData("Blood", "")]
    [InlineData("Blood", "  ")]
    [InlineData("Blood", null)]
    public void Collect_rejects_an_empty_sample_type_or_barcode(string? sampleType, string? barcode)
    {
        Assert.Throws<DomainException>(() => Sample.Collect(5, sampleType!, Collected, 7, barcode!, Now));
    }

    [Fact]
    public void Collect_rejects_values_longer_than_their_columns()
    {
        var longType = new string('t', Sample.SampleTypeMaxLength + 1);
        var longBarcode = new string('b', Sample.BarcodeMaxLength + 1);

        Assert.Throws<DomainException>(() => Sample.Collect(5, longType, Collected, 7, "BC-1", Now));
        Assert.Throws<DomainException>(() => Sample.Collect(5, "Blood", Collected, 7, longBarcode, Now));
    }

    [Fact]
    public void Collect_rejects_a_collection_date_in_the_future()
    {
        Assert.Throws<DomainException>(() => Sample.Collect(5, "Blood", Now.AddSeconds(1), 7, "BC-1", Now));
    }

    [Fact]
    public void The_sample_type_is_compared_without_letter_case()
    {
        var sample = NewSample();

        Assert.True(sample.IsOfType("BLOOD"));
        Assert.True(sample.IsOfType(" blood "));
        Assert.False(sample.IsOfType("Urine"));
    }

    // Receive

    [Fact]
    public void Receive_moves_a_collected_sample_to_received_and_adds_SampleReceived()
    {
        var sample = NewSample();

        sample.Receive(Now);

        Assert.Equal(SampleStatus.Received, sample.Status);
        var e = Assert.IsType<SampleReceived>(Assert.Single(sample.DomainEvents));
        Assert.Equal(new SampleReceived(sample.Id, 5, "Blood", Collected, Now), e);
    }

    [Theory]
    [InlineData(SampleStatus.Received)]
    [InlineData(SampleStatus.Processing)]
    [InlineData(SampleStatus.Completed)]
    [InlineData(SampleStatus.Cancelled)]
    public void Receive_is_refused_unless_collected(SampleStatus status)
    {
        var sample = InStatus(status);

        var ex = Assert.Throws<DomainException>(() => sample.Receive(Now));

        Assert.Contains(status.ToString(), ex.Message);
        Assert.Equal(status, sample.Status);
        Assert.Empty(sample.DomainEvents);
    }

    // MarkProcessing

    [Fact]
    public void MarkProcessing_moves_a_received_sample_to_processing()
    {
        var sample = InStatus(SampleStatus.Received);

        sample.MarkProcessing();

        Assert.Equal(SampleStatus.Processing, sample.Status);
    }

    [Fact]
    public void MarkProcessing_twice_has_no_further_effect()
    {
        var sample = InStatus(SampleStatus.Received);

        sample.MarkProcessing();
        sample.MarkProcessing();

        Assert.Equal(SampleStatus.Processing, sample.Status);
        Assert.Empty(sample.DomainEvents);
    }

    [Theory]
    [InlineData(SampleStatus.Collected)]
    [InlineData(SampleStatus.Completed)]
    [InlineData(SampleStatus.Cancelled)]
    public void MarkProcessing_is_refused_unless_received_or_processing(SampleStatus status)
    {
        var sample = InStatus(status);

        Assert.Throws<DomainException>(() => sample.MarkProcessing());
        Assert.Equal(status, sample.Status);
    }

    // Complete

    [Fact]
    public void Complete_without_open_processes_moves_a_processing_sample_to_completed()
    {
        var sample = InStatus(SampleStatus.Processing);

        sample.Complete(hasOpenProcesses: false);

        Assert.Equal(SampleStatus.Completed, sample.Status);
    }

    [Fact]
    public void Complete_with_open_processes_is_refused()
    {
        var sample = InStatus(SampleStatus.Processing);

        var ex = Assert.Throws<DomainException>(() => sample.Complete(hasOpenProcesses: true));

        Assert.Contains("open processes", ex.Message);
        Assert.Equal(SampleStatus.Processing, sample.Status);
    }

    [Theory]
    [InlineData(SampleStatus.Collected)]
    [InlineData(SampleStatus.Received)]
    [InlineData(SampleStatus.Completed)]
    [InlineData(SampleStatus.Cancelled)]
    public void Complete_is_refused_unless_processing(SampleStatus status)
    {
        var sample = InStatus(status);

        Assert.Throws<DomainException>(() => sample.Complete(hasOpenProcesses: false));
        Assert.Equal(status, sample.Status);
    }

    // Cancel

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void Cancel_is_allowed_before_completion_and_refused_after(SampleStatus status)
    {
        var sample = InStatus(status);
        var allowed = status is SampleStatus.Collected or SampleStatus.Received or SampleStatus.Processing;

        if (allowed)
        {
            sample.Cancel();
            Assert.Equal(SampleStatus.Cancelled, sample.Status);
        }
        else
        {
            Assert.Throws<DomainException>(() => sample.Cancel());
            Assert.Equal(status, sample.Status);
        }
    }
}
