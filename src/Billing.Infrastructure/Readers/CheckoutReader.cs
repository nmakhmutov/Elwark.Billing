using Billing.Application.Checkouts;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class CheckoutReader(BillingDbContext context) : ICheckoutReader
{
    private IQueryable<Checkout> Available => context.Set<Checkout>()
        .Where(checkout => checkout.ReturnUrl != null)
        .Where(checkout => !context.Set<AccountDeletionJob>().Any(job => job.AccountId == checkout.AccountId));

    public Task<CheckoutSummary?> FindAsync(
        ProductId productId,
        AccountId accountId,
        CheckoutId id,
        CancellationToken cancellationToken
    ) =>
        Available
            .AsNoTracking()
            .Where(checkout => checkout.Id == id
                && checkout.ProductId == productId
                && checkout.AccountId == accountId)
            .Select(checkout => new CheckoutSummary(checkout.Status, checkout.Url, checkout.ExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<FakeCheckoutDetails?> FindFakeAsync(CheckoutId id, CancellationToken cancellationToken) =>
        Available
            .AsNoTracking()
            .Where(checkout => checkout.Id == id && checkout.ProviderId == PaymentProvider.Fake)
            .Select(checkout => new FakeCheckoutDetails(
                checkout.Sku,
                checkout.Price,
                checkout.Status,
                checkout.Url != null,
                checkout.ExpiresAt,
                checkout.ReturnUrl!.Value,
                checkout.SupersededAt != null,
                checkout.DeclinedAt != null
            ))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<StoredCheckout?> FindByProviderAsync(
        ProviderId providerId,
        CheckoutId id,
        CancellationToken cancellationToken
    ) =>
        ReadAsync(
            Available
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
                checkout.ReturnUrl!.Value,
                checkout.SupersededAt,
                checkout.DeclinedAt,
                checkout.ProviderOrderId
            ))
            .SingleOrDefaultAsync(cancellationToken);
}
