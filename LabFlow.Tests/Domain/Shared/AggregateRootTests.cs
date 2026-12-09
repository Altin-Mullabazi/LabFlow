using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.Shared;

public class AggregateRootTests
{
    private sealed record SomethingHappened(DateTime OccurredAt) : IDomainEvent;

    private sealed class TestRoot : AggregateRoot
    {
        public void DoSomething() => AddEvent(new SomethingHappened(DateTime.UtcNow));
    }

    [Fact]
    public void New_root_has_version_zero_and_no_events()
    {
        var root = new TestRoot();

        Assert.Equal(0, root.Version);
        Assert.Empty(root.DomainEvents);
        Assert.False(root.TouchRequested);
    }

    [Fact]
    public void Touch_sets_the_flag_and_does_not_change_version()
    {
        var root = new TestRoot();

        root.Touch();

        Assert.True(root.TouchRequested);
        Assert.Equal(0, root.Version);
    }

    [Fact]
    public void AcknowledgeSaved_clears_the_touch_flag()
    {
        var root = new TestRoot();
        root.Touch();

        root.AcknowledgeSaved();

        Assert.False(root.TouchRequested);
    }

    [Fact]
    public void AddEvent_collects_events_and_ClearEvents_removes_them()
    {
        var root = new TestRoot();

        root.DoSomething();
        root.DoSomething();
        Assert.Equal(2, root.DomainEvents.Count);

        root.ClearEvents();
        Assert.Empty(root.DomainEvents);
    }

    [Fact]
    public void DomainException_carries_the_message()
    {
        var ex = new DomainException("rule broken");
        Assert.Equal("rule broken", ex.Message);
    }
}
