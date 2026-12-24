namespace Billing.Domain.Checkouts;

public sealed record CheckoutQuote(
    PriceId PriceId,
    Money Price,
    SkuAttributes Attributes,
    ProviderId ProviderId,
    ProviderItem ProviderItem
);
