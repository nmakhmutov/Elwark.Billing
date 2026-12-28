using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Application.Payments;

public closed record PaymentNotification(ProviderEventId EventId, ProviderOrderId OrderId, Money Amount)
{
    public sealed record Paid(
        ProviderEventId EventId,
        ProviderOrderId OrderId,
        Money Amount,
        CheckoutId CheckoutId,
        ProviderItem Item
    ) : PaymentNotification(EventId, OrderId, Amount)
    {
        public static Paid Create(
            ProviderEventId eventId,
            ProviderOrderId orderId,
            Money amount,
            CheckoutId checkoutId,
            ProviderItem item
        ) =>
            new(eventId, orderId, amount, checkoutId, item);
    }

    public sealed record Declined(
        ProviderEventId EventId,
        ProviderOrderId OrderId,
        Money Amount,
        CheckoutId CheckoutId,
        ProviderItem? Item
    ) : PaymentNotification(EventId, OrderId, Amount)
    {
        public static Declined Create(
            ProviderEventId eventId,
            ProviderOrderId orderId,
            Money amount,
            CheckoutId checkoutId,
            ProviderItem? item
        ) =>
            new(eventId, orderId, amount, checkoutId, item);
    }

    public sealed record Reversed(
        ProviderEventId EventId,
        ProviderOrderId OrderId,
        Money Amount,
        CheckoutId? CheckoutId,
        ReversalReason Reason,
        int? RefundSequence
    ) : PaymentNotification(EventId, OrderId, Amount)
    {
        public static Reversed Create(
            ProviderEventId eventId,
            ProviderOrderId orderId,
            Money amount,
            CheckoutId? checkoutId,
            ReversalReason reason,
            int? refundSequence = null
        ) =>
            new(eventId, orderId, amount, checkoutId, reason, refundSequence);
    }
}
