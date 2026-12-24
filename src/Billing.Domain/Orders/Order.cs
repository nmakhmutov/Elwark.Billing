using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.Orders.Events;

namespace Billing.Domain.Orders;

public sealed class Order : AggregateRoot
{
    public static readonly TimeSpan RefundRepeatDelay = TimeSpan.FromMinutes(1);

    private Order()
    {
    }

    public OrderId Id { get; private set; }

    public CheckoutId CheckoutId { get; private set; }

    public ProductId ProductId { get; private set; }

    public AccountId AccountId { get; private set; }

    public SkuId Sku { get; private set; }

    public PriceId PriceId { get; private set; }

    public Money Price { get; private set; }

    public SkuAttributes Attributes { get; private set; } = SkuAttributes.None;

    public ProviderId ProviderId { get; private set; }

    public ProviderItem ProviderItem { get; private set; }

    public ProviderOrderId ProviderOrderId { get; private set; }

    public OrderStatus Status { get; private set; }

    public ReversalReason? ReversalReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PurchasedAt { get; private set; }

    public DateTimeOffset? ReversedAt { get; private set; }

    public DateTimeOffset? RefundRequestedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Order Open(OrderId id, Checkout checkout, ProviderOrderId providerOrderId, DateTimeOffset now)
    {
        if (id.IsEmpty || providerOrderId.IsEmpty)
            throw OrderException.IdentityRequired();

        var createdAt = now.ToStoredPrecision();

        return new Order
        {
            Id = id,
            CheckoutId = checkout.Id,
            ProductId = checkout.ProductId,
            AccountId = checkout.AccountId,
            Sku = checkout.Sku,
            PriceId = checkout.PriceId,
            Price = checkout.Price,
            Attributes = checkout.Attributes,
            ProviderId = checkout.ProviderId,
            ProviderItem = checkout.ProviderItem,
            ProviderOrderId = providerOrderId,
            Status = OrderStatus.Pending,
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };
    }

    public OrderPaymentResult Pay(DateTimeOffset now)
    {
        if (Status == OrderStatus.Paid)
            return new OrderPaymentResult.AlreadyPaid();

        if (Status == OrderStatus.Reversed)
            return new OrderPaymentResult.AlreadyReversed();

        Status = OrderStatus.Paid;
        PurchasedAt = now.ToStoredPrecision();
        UpdatedAt = PurchasedAt.Value;
        Raise(new OrderEvent.PurchaseCompleted(Id, AccountId, Sku, Attributes, Price, UpdatedAt));

        return new OrderPaymentResult.Paid();
    }

    public OrderDeclineResult Decline(DateTimeOffset now)
    {
        if (Status == OrderStatus.Paid)
            return new OrderDeclineResult.AlreadyPaid();

        if (Status == OrderStatus.Reversed)
            return new OrderDeclineResult.AlreadyReversed();

        if (Status == OrderStatus.Declined)
            return new OrderDeclineResult.AlreadyDeclined();

        Status = OrderStatus.Declined;
        UpdatedAt = now.ToStoredPrecision();

        return new OrderDeclineResult.Declined();
    }

    public OrderReversalResult Reverse(Money amount, ReversalReason reason, DateTimeOffset now)
    {
        if (reason is not (Orders.ReversalReason.Refund or Orders.ReversalReason.Chargeback))
            throw OrderException.ReasonRequired();

        if (amount != Price)
            return new OrderReversalResult.AmountMismatch();

        if (Status == OrderStatus.Reversed)
            return new OrderReversalResult.AlreadyReversed();

        var purchased = Status == OrderStatus.Paid;
        Status = OrderStatus.Reversed;
        ReversalReason = reason;
        ReversedAt = now.ToStoredPrecision();
        UpdatedAt = ReversedAt.Value;
        if (purchased)
            Raise(new OrderEvent.PurchaseReversed(Id, reason, UpdatedAt));

        return new OrderReversalResult.Applied();
    }

    public OrderRefundResult RequestRefund(bool repeatable, DateTimeOffset now)
    {
        if (Status == OrderStatus.Reversed)
            return new OrderRefundResult.AlreadyReversed();

        if (Status != OrderStatus.Paid)
            return new OrderRefundResult.NotPaid();

        if (RefundRequestedAt is { } requestedAt && (!repeatable || now - requestedAt < RefundRepeatDelay))
            return new OrderRefundResult.Outstanding();

        RefundRequestedAt = now.ToStoredPrecision();
        UpdatedAt = RefundRequestedAt.Value;

        return new OrderRefundResult.Requested();
    }

    public OrderRefundWithdrawalResult WithdrawRefund(DateTimeOffset now)
    {
        if (RefundRequestedAt is null)
            return new OrderRefundWithdrawalResult.NotRequested();

        RefundRequestedAt = null;
        UpdatedAt = now.ToStoredPrecision();

        return new OrderRefundWithdrawalResult.Withdrawn();
    }
}
