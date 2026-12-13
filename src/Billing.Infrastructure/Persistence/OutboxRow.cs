using Billing.Domain;

namespace Billing.Infrastructure.Persistence;

internal sealed class OutboxRow
{
    public BillingEventId Id { get; private set; }

    public ProductId ProductId { get; private set; }

    public OrderId OrderId { get; private set; }

    public string EventType { get; private set; } = null!;

    public string Payload { get; private set; } = null!;

    public DateTimeOffset OccurredAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }
}
