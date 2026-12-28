using Billing.Application.Payments;
using Billing.Application.Payments.RefundChecks;
using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Application.Orders;

public interface IOrderLedgerReader
{
    Task<IReadOnlyList<OrderDetails>> ListAsync(OrderId? after, int count, CancellationToken cancellationToken);

    Task<OrderDetails?> FindAsync(OrderId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentEventDetails>?> ListEventsAsync(
        OrderId orderId,
        int offset,
        int count,
        CancellationToken cancellationToken
    );
}

public sealed record OrderDetails(
    OrderId Id,
    AccountId? AccountId,
    SkuId Sku,
    Money Price,
    OrderStatus Status,
    SkuAttributes Attributes,
    ProviderId ProviderId,
    ProviderItem ProviderItem,
    PriceId PriceId,
    ProviderOrderId ProviderOrderId,
    RefundReviewItem? PendingRefund = null
);

public sealed record PaymentEventDetails(EventId Id, ProviderEventStatus Status);
