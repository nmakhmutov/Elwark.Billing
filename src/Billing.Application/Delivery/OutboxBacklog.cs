using Billing.Domain;

namespace Billing.Application.Delivery;

public sealed record OutboxBacklog(ProductId ProductId, long Count, DateTimeOffset OldestOccurredAt);
