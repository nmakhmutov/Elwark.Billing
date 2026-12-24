using Billing.Application.Delivery;
using Billing.Domain;

namespace Billing.Integration.Tests.Support;

internal sealed class UnusedEventSender : IBillingEventSender
{
    public IReadOnlyCollection<ProductId> Products => [];

    public Task<DeliveryResult> SendAsync(
        ProductId product,
        BillingEvent billingEvent,
        CancellationToken cancellationToken
    ) =>
        throw new InvalidOperationException("The fixture does not deliver events.");
}
