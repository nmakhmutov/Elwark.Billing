using System.Collections.Immutable;
using Billing.Domain;
using Billing.Domain.Orders;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Delivery;

public closed record BillingEvent(EventId Id, OrderId OrderId, DateTimeOffset OccurredAt)
{
    public sealed record PurchaseCompleted(
        EventId Id,
        OrderId OrderId,
        AccountId AccountId,
        SkuId Sku,
        ImmutableArray<SkuAttribute> Attributes,
        Money Price,
        DateTimeOffset OccurredAt
    ) : BillingEvent(Id, OrderId, OccurredAt);

    public sealed record PurchaseReversed(
        EventId Id,
        OrderId OrderId,
        ReversalReason Reason,
        DateTimeOffset OccurredAt
    ) : BillingEvent(Id, OrderId, OccurredAt);
}
