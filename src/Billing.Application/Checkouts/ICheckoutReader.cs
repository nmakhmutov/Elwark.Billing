using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Checkouts;

public interface ICheckoutReader
{
    Task<StoredCheckout?> FindAsync(
        ProductId productId,
        AccountId accountId,
        CheckoutId id,
        CancellationToken cancellationToken
    );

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
    DateTimeOffset? DeclinedAt
);
