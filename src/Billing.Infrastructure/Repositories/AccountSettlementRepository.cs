using Billing.Application.AccountEvents;
using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class AccountSettlementRepository(BillingDbContext context, TimeProvider clock)
    : IAccountSettlementRepository
{
    private const int CheckoutBatchSize = 8;

    public Task<bool> HasOverdueReceiptsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        context.Set<AccountDeletionReceipt>().AnyAsync(row => row.ReceivedAt <= cutoff, cancellationToken);

    public async Task<int> PurgeReceiptsAsync(DateTimeOffset cutoff, int limit, CancellationToken cancellationToken)
    {
        var ids = await context.Set<AccountDeletionReceipt>()
            .Where(row => row.ReceivedAt <= cutoff)
            .OrderBy(row => row.ReceivedAt)
            .ThenBy(row => row.EventId)
            .Take(limit)
            .Select(row => row.EventId)
            .SkipLocked()
            .ToListAsync(cancellationToken);
        if (ids.IsEmpty)
            return 0;

        var removed = await context.Set<AccountDeletionReceipt>()
            .Where(row => ids.Contains(row.EventId))
            .ExecuteDeleteAsync(cancellationToken);

        return removed;
    }

    public async Task<AccountSettlement?> ClaimAsync(EventLease lease, CancellationToken cancellationToken)
    {
        var job = await context.Set<AccountDeletionJob>()
            .Where(row => row.NextAttemptAt <= lease.Now)
            .OrderBy(row => row.NextAttemptAt)
            .ThenBy(row => row.AccountId)
            .SkipLocked()
            .FirstOrDefaultAsync(cancellationToken);
        if (job is null)
            return null;

        job.Claim(lease.Id, lease.Until);
        var checkouts = await context.Set<Checkout>()
            .Where(checkout => checkout.AccountId == job.AccountId)
            .Where(checkout => !context.Set<Order>().Any(order => order.CheckoutId == checkout.Id
                && (order.Status == OrderStatus.Paid || order.Status == OrderStatus.Reversed)))
            .OrderBy(checkout => checkout.UpdatedAt)
            .ThenBy(checkout => checkout.Id)
            .Take(CheckoutBatchSize)
            .Select(checkout => new ClosingCheckout(checkout.Id, checkout.ProviderId))
            .ToListAsync(cancellationToken);

        return new AccountSettlement(job.AccountId, lease.Id, checkouts);
    }

    public async Task<bool> FinishAsync(
        AccountSettlement settlement,
        IReadOnlyDictionary<CheckoutId, ProviderOrderId> unpaid,
        IReadOnlySet<CheckoutId> checkedCheckouts,
        CancellationToken cancellationToken
    )
    {
        var buyer = settlement.AccountId;
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForAccount(buyer), cancellationToken);
        var job = await context.Set<AccountDeletionJob>()
            .ForUpdate()
            .SingleOrDefaultAsync(row => row.AccountId == buyer, cancellationToken);
        if (job is null || job.LeaseId != settlement.LeaseId || job.NextAttemptAt <= clock.UtcNow)
            return false;

        await LockOrdersAsync(settlement, unpaid, cancellationToken);
        var checkouts = await context.Set<Checkout>()
            .Where(row => row.AccountId == buyer)
            .OrderBy(row => row.Id)
            .ForUpdate()
            .ToListAsync(cancellationToken);
        var orders = await context.Set<Order>()
            .Where(order => order.AccountId == buyer)
            .OrderBy(order => order.Id)
            .ForUpdate()
            .ToListAsync(cancellationToken);
        var orderIds = orders.Select(order => order.Id).ToArray();
        await context.Set<ManualRefundAttempt>()
            .Where(attempt => orderIds.Contains(attempt.OrderId))
            .LoadAsync(cancellationToken);
        await context.Set<OutboxRow>()
            .Where(row => orderIds.Contains(row.OrderId))
            .ExecuteDeleteAsync(cancellationToken);

        var remaining = false;
        var byCheckout = orders.ToLookup(order => order.CheckoutId);
        foreach (var checkout in checkouts)
        {
            var linked = byCheckout[checkout.Id].ToArray();
            var wasUnpaid = unpaid.TryGetValue(checkout.Id, out var closedOrder);
            var numbers = linked.Select(order => order.ProviderOrderId).ToList();
            if (wasUnpaid)
                numbers.Add(closedOrder);
            if (checkout.ProviderOrderId is { } recorded)
                numbers.Add(recorded);
            var events = context.Set<ProviderEventRow>()
                .Where(row => row.CheckoutId == checkout.Id
                    || row.ProviderId == checkout.ProviderId && numbers.Contains(row.ProviderOrderId));
            var unsettled = await events
                .AnyAsync(row => row.Status != ProviderEventStatus.Processed, cancellationToken);
            var hasMoney = linked.Any(order => order.Status is OrderStatus.Paid or OrderStatus.Reversed);
            var pending = linked.Any(order => order.Status == OrderStatus.Pending);
            foreach (var order in linked.Where(order => order.Status is OrderStatus.Paid or OrderStatus.Reversed))
                order.RestrictBuyerData(clock.UtcNow);
            if (unsettled || pending && !wasUnpaid
                || !hasMoney && (!wasUnpaid || checkout.Status == CheckoutStatus.Completed))
            {
                if (checkedCheckouts.Contains(checkout.Id))
                    checkout.RecordClosureCheck(clock.UtcNow);
                remaining = true;
                continue;
            }

            foreach (var order in linked)
            {
                if (order.HasSettled)
                    order.DetachBuyer(clock.UtcNow);
                else if (order.Status is OrderStatus.Paid or OrderStatus.Reversed)
                    remaining = true;
                else
                    context.Remove(order);
            }

            await events.Where(row => row.CheckoutId == checkout.Id && row.Kind == ProviderEventKind.Declined)
                .ExecuteDeleteAsync(cancellationToken);
            context.Remove(checkout);
        }

        var checkoutIds = checkouts.Select(checkout => checkout.Id).ToHashSet();
        foreach (var orphan in orders.Where(order => !checkoutIds.Contains(order.CheckoutId)))
        {
            if (orphan.Status is OrderStatus.Paid or OrderStatus.Reversed)
                orphan.RestrictBuyerData(clock.UtcNow);
            var unsettled = await context.Set<ProviderEventRow>()
                .AnyAsync(row => (row.CheckoutId == orphan.CheckoutId
                    || row.ProviderId == orphan.ProviderId && row.ProviderOrderId == orphan.ProviderOrderId)
                    && row.Status != ProviderEventStatus.Processed, cancellationToken);
            if (unsettled || !orphan.HasSettled)
                remaining = true;
            else
                orphan.DetachBuyer(clock.UtcNow);
        }

        if (!remaining)
            context.Remove(job);

        return job.NextAttemptAt > clock.UtcNow;
    }

    private async Task LockOrdersAsync(
        AccountSettlement settlement,
        IReadOnlyDictionary<CheckoutId, ProviderOrderId> unpaid,
        CancellationToken cancellationToken
    )
    {
        var orderKeys = await context.Set<Order>()
            .Where(order => order.AccountId == settlement.AccountId)
            .Select(order => new { order.ProviderId, order.ProviderOrderId })
            .ToListAsync(cancellationToken);
        var confirmedKeys = settlement.Checkouts.Where(checkout => unpaid.ContainsKey(checkout.Id))
            .Select(checkout => new { checkout.ProviderId, ProviderOrderId = unpaid[checkout.Id] });
        foreach (var key in orderKeys.Concat(confirmedKeys)
                     .Distinct()
                     .OrderBy(key => key.ProviderId.Value, StringComparer.Ordinal)
                     .ThenBy(key => key.ProviderOrderId.Value, StringComparer.Ordinal))
        {
            var advisory = AdvisoryLockKey.ForOrder(key.ProviderId, key.ProviderOrderId);
            await context.Database.LockAdvisoryAsync(advisory, cancellationToken);
        }
    }

}
