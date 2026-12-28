using Billing.Application.AccountEvents;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class AccountDeletionRepository(BillingDbContext context) : IAccountDeletionRepository
{
    public async Task<AccountDeletionResult> RecordAsync(
        EventId eventId,
        AccountId accountId,
        DateTimeOffset occurredAt,
        DateTimeOffset receivedAt,
        CancellationToken cancellationToken
    )
    {
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForAccountEvent(eventId), cancellationToken);
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForAccount(accountId), cancellationToken);
        var existing = await context.Set<AccountDeletionReceipt>()
            .SingleOrDefaultAsync(row => row.EventId == eventId, cancellationToken);
        if (existing is not null && !existing.Matches(accountId, occurredAt))
            return new AccountDeletionResult.Conflict();

        if (existing is null)
            context.Add(AccountDeletionReceipt.Create(eventId, accountId, occurredAt, receivedAt));
        var hasCheckout = await context.Set<Checkout>().AnyAsync(row => row.AccountId == accountId, cancellationToken);
        var hasOrder = await context.Set<Order>().AnyAsync(row => row.AccountId == accountId, cancellationToken);
        var hasJob = await context.Set<AccountDeletionJob>()
            .AnyAsync(row => row.AccountId == accountId, cancellationToken);
        if ((hasCheckout || hasOrder) && !hasJob)
            context.Add(AccountDeletionJob.Create(accountId, receivedAt));

        await context.Set<Checkout>()
            .Where(checkout => checkout.AccountId == accountId && checkout.ReturnUrl != null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(checkout => checkout.Url, (HostedUrl?)null)
                .SetProperty(checkout => checkout.IdempotencyKey, (IdempotencyKey?)null)
                .SetProperty(checkout => checkout.ReturnUrl, (ReturnUrl?)null)
                .SetProperty(checkout => checkout.Country, (Country?)null)
                .SetProperty(checkout => checkout.Attributes, SkuAttributes.None)
                .SetProperty(checkout => checkout.UpdatedAt, receivedAt), cancellationToken);
        await context.Set<OutboxRow>()
            .Where(row => context.Set<Order>().Any(order => order.Id == row.OrderId && order.AccountId == accountId))
            .ExecuteDeleteAsync(cancellationToken);

        return existing is null ? new AccountDeletionResult.Applied() : new AccountDeletionResult.AlreadyApplied();
    }
}
