using Billing.Application.Checkouts;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class CheckoutRepository(BillingDbContext context) : ICheckoutRepository
{
    public Task<AccountId?> FindOwnerAsync(CheckoutId id, CancellationToken cancellationToken) =>
        context.Set<Checkout>()
            .Where(checkout => checkout.Id == id)
            .Select(checkout => (AccountId?)checkout.AccountId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> LockActiveAccountAsync(AccountId accountId, CancellationToken cancellationToken)
    {
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForAccount(accountId), cancellationToken);
        var deleting = await context.Set<AccountDeletionJob>()
            .AnyAsync(row => row.AccountId == accountId, cancellationToken);
        if (deleting)
            return false;

        var fingerprint = AccountDeletionReceipt.Fingerprint(accountId);
        var deleted = await context.Set<AccountDeletionReceipt>()
            .AnyAsync(row => row.AccountFingerprint == fingerprint, cancellationToken);

        return !deleted;
    }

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
