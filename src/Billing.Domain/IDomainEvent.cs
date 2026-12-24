namespace Billing.Domain;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
