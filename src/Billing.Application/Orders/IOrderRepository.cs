using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Application.Orders;

public interface IOrderRepository
{
    Task LockAsync(ProviderId provider, ProviderOrderId orderId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Order>> LoadLinkedAsync(ProviderId provider, CheckoutId checkout, CancellationToken cancellationToken);

    Task<Order?> LoadForRefundAsync(OrderId id, CancellationToken cancellationToken);

    Task<Order?> LoadAsync(OrderId id, CancellationToken cancellationToken);

    Task<Order?> LoadAsync(ProviderId provider, ProviderOrderId orderId, CancellationToken cancellationToken);

    Task<AccountId?> FindBuyerAsync(ProviderId provider, ProviderOrderId orderId, CancellationToken cancellationToken);

    Task<CheckoutId?> FindCheckoutAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    );

    void Add(Order order);
}
