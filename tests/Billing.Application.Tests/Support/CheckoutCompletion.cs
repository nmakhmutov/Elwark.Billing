using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Tests.Support;

internal static class CheckoutCompletion
{
    private const string OrderNumber = "order-1";

    extension(Checkout checkout)
    {
        internal void MarkCompleted()
        {
            var payment = new PaymentConfirmation(
                checkout.ProviderId,
                new ProviderOrderId(OrderNumber),
                checkout.Price,
                checkout.ProviderItem
            );
            checkout.ConfirmPayment(payment, checkout.CreatedAt);
        }
    }
}
