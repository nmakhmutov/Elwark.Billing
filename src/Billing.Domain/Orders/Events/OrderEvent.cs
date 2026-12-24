namespace Billing.Domain.Orders.Events;

public closed record OrderEvent(OrderId OrderId, DateTimeOffset OccurredAt) : IDomainEvent
{
    public sealed record PurchaseCompleted(
        OrderId OrderId,
        AccountId AccountId,
        SkuId Sku,
        SkuAttributes Attributes,
        Money Price,
        DateTimeOffset OccurredAt
    ) : OrderEvent(OrderId, OccurredAt);

    public sealed record PurchaseReversed(OrderId OrderId, ReversalReason Reason, DateTimeOffset OccurredAt)
        : OrderEvent(OrderId, OccurredAt);
}
