using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Checkouts;

public interface ICheckoutReader
{
    Task<CheckoutSummary?> FindAsync(
        ProductId productId,
        AccountId accountId,
        CheckoutId id,
        CancellationToken cancellationToken
    );

    Task<FakeCheckoutDetails?> FindFakeAsync(CheckoutId id, CancellationToken cancellationToken);

    Task<StoredCheckout?> FindByProviderAsync(
        ProviderId providerId,
        CheckoutId id,
        CancellationToken cancellationToken
    );
}

public sealed record StoredCheckout(
    SkuId Sku,
    Money Price,
    CheckoutStatus Status,
    HostedUrl? Url,
    DateTimeOffset ExpiresAt,
    ProviderItem ProviderItem,
    ReturnUrl ReturnUrl,
    DateTimeOffset? SupersededAt,
    DateTimeOffset? DeclinedAt,
    ProviderOrderId? ProviderOrderId = null
);

public sealed record CheckoutSummary(CheckoutStatus Status, HostedUrl? Url, DateTimeOffset ExpiresAt);

public sealed record FakeCheckoutDetails(
    SkuId Sku,
    Money Price,
    CheckoutStatus Status,
    bool HasUrl,
    DateTimeOffset ExpiresAt,
    ReturnUrl ReturnUrl,
    bool Superseded,
    bool Declined
)
{
    public static FakeCheckoutDetails From(StoredCheckout stored) =>
        new(
            stored.Sku,
            stored.Price,
            stored.Status,
            stored.Url is not null,
            stored.ExpiresAt,
            stored.ReturnUrl,
            stored.SupersededAt is not null,
            stored.DeclinedAt is not null
        );
}
