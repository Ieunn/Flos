using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Flos.Core.Tests;

public sealed class HostUtilityTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InboxRequiresPositiveCapacity(int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundedInbox<int>(capacity));
    }

    [Fact]
    public void InboxPreservesAcceptedItemsAcrossCloseAndFinalDrain()
    {
        using var inbox = new BoundedInbox<int>(2);
        Assert.Equal(InboxWriteResult.Accepted, inbox.TryWrite(10));
        Assert.Equal(InboxWriteResult.Accepted, inbox.TryWrite(20));
        Assert.Equal(InboxWriteResult.Full, inbox.TryWrite(30));
        Assert.True(inbox.Close());
        Assert.False(inbox.Close());
        Assert.True(inbox.IsClosed);
        Assert.Equal(InboxWriteResult.Closed, inbox.TryWrite(40));

        InboxBatch<int> batch = inbox.DetachAll();
        Assert.Equal(new[] { 10, 20 }, batch.Items.ToArray());
        batch.Dispose();

        InboxBatch<int> empty = inbox.DetachAll();
        Assert.Equal(0, empty.Count);
        empty.Dispose();
    }

    [Fact]
    public void InboxRejectsSecondConsumerUntilLeaseReturns()
    {
        using var inbox = new BoundedInbox<int>(2);
        Assert.Equal(InboxWriteResult.Accepted, inbox.TryWrite(1));
        InboxBatch<int> first = inbox.DetachAll();

        Exception? observed = null;
        try
        {
            InboxBatch<int> unexpected = inbox.DetachAll();
            unexpected.Dispose();
        }
        catch (Exception error)
        {
            observed = error;
        }

        Assert.IsType<InvalidOperationException>(observed);
        first.Dispose();
    }

    [Fact]
    public void InboxAdmitsExactlyCapacityAcrossConcurrentProducers()
    {
        const int capacity = 64;
        using var inbox = new BoundedInbox<int>(capacity);
        var results = new ConcurrentBag<InboxWriteResult>();

        Parallel.For(0, 256, value => results.Add(inbox.TryWrite(value)));

        Assert.Equal(capacity, results.Count(static result => result == InboxWriteResult.Accepted));
        Assert.Equal(256 - capacity, results.Count(static result => result == InboxWriteResult.Full));
        InboxBatch<int> batch = inbox.DetachAll();
        Assert.Equal(capacity, batch.Count);
        Assert.Equal(capacity, batch.Items.ToArray().Distinct().Count());
        batch.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void FixedStepRequiresPositiveDuration(long ticks)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new FixedStepAccumulator(TimeSpan.FromTicks(ticks)));
    }

    [Fact]
    public void FixedStepReportsConsumesAndDiscardsExactBoundaries()
    {
        var accumulator = new FixedStepAccumulator(TimeSpan.FromTicks(10));
        accumulator.Add(TimeSpan.FromTicks(25));

        Assert.Equal(2, accumulator.WholeStepsDue);
        Assert.Equal(TimeSpan.FromTicks(5), accumulator.Remainder);
        Assert.Equal(0.5, accumulator.RemainderRatio);

        accumulator.ConsumeOne();
        Assert.Equal(TimeSpan.FromTicks(15), accumulator.Backlog);
        Assert.Equal(1, accumulator.DiscardWholeSteps());
        Assert.Equal(TimeSpan.FromTicks(5), accumulator.Backlog);
        Assert.Throws<InvalidOperationException>(() => accumulator.ConsumeOne());

        accumulator.Reset();
        Assert.Equal(TimeSpan.Zero, accumulator.Backlog);
    }

    [Fact]
    public void FixedStepRejectsInvalidAddWithoutChangingBacklog()
    {
        var accumulator = new FixedStepAccumulator(TimeSpan.FromTicks(1));
        accumulator.Add(TimeSpan.MaxValue);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => accumulator.Add(TimeSpan.FromTicks(-1)));
        Assert.Equal(TimeSpan.MaxValue, accumulator.Backlog);
        Assert.Throws<OverflowException>(() => accumulator.Add(TimeSpan.FromTicks(1)));
        Assert.Equal(TimeSpan.MaxValue, accumulator.Backlog);
    }
}
