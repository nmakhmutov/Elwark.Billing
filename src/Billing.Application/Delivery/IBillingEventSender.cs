using Billing.Domain;

namespace Billing.Application.Delivery;

public interface IBillingEventSender
{
    IReadOnlyCollection<ProductId> Products { get; }

    Task<DeliveryResult> SendAsync(ProductId product, BillingEvent billingEvent, CancellationToken cancellationToken);
}
