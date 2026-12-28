using Billing.Application.Payments;
using Billing.Domain;

namespace Billing.Application.Providers;

public interface IPaymentSimulator
{
    ProviderId Id { get; }

    PaymentNotification Pay(CheckoutId checkout, ProviderItem item, Money amount);

    PaymentNotification Decline(CheckoutId checkout, ProviderItem item, Money amount);

    PaymentNotification Refund(CheckoutId checkout, ProviderOrderId payment, Money amount);
}
