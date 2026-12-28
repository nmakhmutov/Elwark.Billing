using Billing.Domain;

namespace Billing.Application.Providers;

public sealed record ProviderRefundRequest(
    OrderId OrderId,
    int Sequence,
    CheckoutId CheckoutId,
    ProviderOrderId ProviderOrderId,
    Money Amount
);
