using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Providers;

public sealed record ProviderCheckoutRequest(
    CheckoutId CheckoutId,
    ProviderItem Item,
    Money Price,
    ReturnUrl ReturnUrl,
    DateTimeOffset ExpiresAt
);
