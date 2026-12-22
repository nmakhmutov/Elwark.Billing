using Billing.Domain;

namespace Billing.Infrastructure.Persistence;

internal sealed record PurchaseReversedPayload(
    EventId EventId,
    OrderId OrderId,
    ReversalReason Reason,
    DateTimeOffset OccurredAt
) : IBillingEventPayload;
