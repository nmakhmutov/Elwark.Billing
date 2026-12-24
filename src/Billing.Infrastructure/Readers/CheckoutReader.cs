using Billing.Application.Checkouts;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class CheckoutReader(BillingDbContext context) : ICheckoutReader
{
    public Task<StoredCheckout?> FindAsync(
        ProductId productId,
        AccountId accountId,
        CheckoutId id,
        CancellationToken cancellationToken
    ) =>
        ReadAsync(
            context.Set<Checkout>()
                .Where(checkout => checkout.Id == id
                    && checkout.ProductId == productId
                    && checkout.AccountId == accountId),
            cancellationToken
        );

    public Task<StoredCheckout?> FindByProviderAsync(
        ProviderId providerId,
        CheckoutId id,
        CancellationToken cancellationToken
    ) =>
        ReadAsync(
            context.Set<Checkout>()
                .Where(checkout => checkout.Id == id && checkout.ProviderId == providerId),
            cancellationToken
        );

    private static Task<StoredCheckout?> ReadAsync(
        IQueryable<Checkout> checkouts,
        CancellationToken cancellationToken
    ) =>
        checkouts
            .AsNoTracking()
            .Select(checkout => new StoredCheckout(
                checkout.Sku,
                checkout.Price,
                checkout.Status,
                checkout.Url,
                checkout.ExpiresAt,
                checkout.ProviderItem,
                checkout.ReturnUrl,
                checkout.SupersededAt,
                checkout.DeclinedAt
            ))
            .SingleOrDefaultAsync(cancellationToken);
}
