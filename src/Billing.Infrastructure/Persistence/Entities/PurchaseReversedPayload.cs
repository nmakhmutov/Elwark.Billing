using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed record PurchaseReversedPayload(
    EventId EventId,
    OrderId OrderId,
    ReversalReason Reason,
    DateTimeOffset OccurredAt
) : IBillingEventPayload;
