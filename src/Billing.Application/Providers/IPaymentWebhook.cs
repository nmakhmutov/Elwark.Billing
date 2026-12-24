using Billing.Domain;

namespace Billing.Application.Providers;

public interface IPaymentWebhook
{
    ProviderId Id { get; }

    bool IsConfigured { get; }

    PaymentWebhookResult Verify(PaymentWebhookDelivery delivery);
}
