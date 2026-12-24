using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed record PurchaseReversedPayload(
    EventId EventId,
    OrderId OrderId,
    ReversalReason Reason,
    DateTimeOffset OccurredAt
) : IBillingEventPayload;
