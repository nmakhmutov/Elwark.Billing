namespace Billing.Domain;

public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public uint Version { get; private set; }

    public IReadOnlyList<IDomainEvent> DomainEvents =>
        _domainEvents.AsReadOnly();

    public IReadOnlyList<IDomainEvent> DequeueEvents()
    {
        var events = _domainEvents.ToArray();
        _domainEvents.Clear();

        return events;
    }

    protected void Raise(IDomainEvent domainEvent) =>
        _domainEvents.Add(domainEvent);
}
