namespace Billing.Domain.Checkouts;

public sealed record CheckoutRequest(
    ProductId ProductId,
    AccountId AccountId,
    IdempotencyKey IdempotencyKey,
    SkuId Sku,
    Country? Country,
    ReturnUrl ReturnUrl
);
