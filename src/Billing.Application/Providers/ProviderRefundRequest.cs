using Billing.Domain;

namespace Billing.Application.Providers;

public sealed record ProviderRefundRequest(
    OrderId OrderId,
    CheckoutId CheckoutId,
    ProviderOrderId ProviderOrderId,
    Money Amount
);
