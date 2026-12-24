using Billing.Application.Checkouts;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class CheckoutRepository(BillingDbContext context) : ICheckoutRepository
{
    public async Task<Checkout?> LoadCurrentAsync(
        ProductId productId,
        AccountId accountId,
        IdempotencyKey idempotencyKey,
        CancellationToken cancellationToken
    )
    {
        var existing = await FindCurrentAsync(productId, accountId, idempotencyKey, cancellationToken);
        if (existing is not null)
            return existing;

        await context.Database.LockAdvisoryAsync(
            AdvisoryLockKey.ForCheckout(productId, accountId, idempotencyKey),
            cancellationToken
        );
        var raced = await FindCurrentAsync(productId, accountId, idempotencyKey, cancellationToken);

        return raced;
    }

    public Task<Checkout?> LoadAsync(CheckoutId id, CancellationToken cancellationToken) =>
        context.Set<Checkout>()
            .ForUpdate()
            .SingleOrDefaultAsync(checkout => checkout.Id == id, cancellationToken);

    public void Add(Checkout checkout) =>
        context.Add(checkout);

    private Task<Checkout?> FindCurrentAsync(
        ProductId productId,
        AccountId accountId,
        IdempotencyKey idempotencyKey,
        CancellationToken cancellationToken
    ) =>
        context.Set<Checkout>()
            .ForUpdate()
            .SingleOrDefaultAsync(
                checkout => checkout.ProductId == productId
                    && checkout.AccountId == accountId
                    && checkout.IdempotencyKey == idempotencyKey
                    && checkout.SupersededAt == null,
                cancellationToken
            );
}
