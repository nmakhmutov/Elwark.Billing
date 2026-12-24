namespace Billing.Domain.Tests;

public sealed class AggregateRootTests
{
    private static readonly DateTimeOffset FirstMoment = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondMoment = FirstMoment.AddMinutes(1);

    [Fact]
    public void DequeueEvents_RaisedEvents_ReturnsThemInOrderAndDrains()
    {
        var root = new ProbeRoot();
        var first = new ProbeEvent(FirstMoment);
        var second = new ProbeEvent(SecondMoment);
        root.Record(first);
        root.Record(second);

        var events = root.DequeueEvents();

        Assert.Equal([first, second], events);
        Assert.Empty(root.DomainEvents);
    }

    [Fact]
    public void DomainEvents_RaisedEvent_ExposesReadOnlyView()
    {
        var root = new ProbeRoot();
        root.Record(new ProbeEvent(FirstMoment));

        var events = root.DomainEvents;

        var list = Assert.IsAssignableFrom<IList<IDomainEvent>>(events);
        Assert.True(list.IsReadOnly);
    }

    private sealed record ProbeEvent(DateTimeOffset OccurredAt) : IDomainEvent;

    private sealed class ProbeRoot : AggregateRoot
    {
        public void Record(IDomainEvent domainEvent) =>
            Raise(domainEvent);
    }
}
