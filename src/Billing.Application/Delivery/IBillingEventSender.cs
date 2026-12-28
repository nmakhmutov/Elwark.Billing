using Billing.Domain;

namespace Billing.Application.Delivery;

public interface IBillingEventSender
{
    static TimeSpan MaximumDuration => TimeSpan.FromSeconds(10);

    IReadOnlyCollection<ProductId> Products { get; }

    Task<DeliveryResult> SendAsync(ProductId product, BillingEvent billingEvent, CancellationToken cancellationToken);
}
