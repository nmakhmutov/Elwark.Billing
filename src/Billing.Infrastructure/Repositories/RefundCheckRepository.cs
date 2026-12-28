using Billing.Application.Payments;
using Billing.Application.Payments.RefundChecks;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class RefundCheckRepository(BillingDbContext context, TimeProvider clock) : IRefundCheckRepository
{
    public async Task<RefundCheckClaim?> ClaimAsync(
        ProviderId provider,
        TimeSpan minimumInterval,
        EventLease lease,
        CancellationToken cancellationToken
    )
    {
        var now = clock.UtcNow;
        var order = await context.Set<Order>()
            .Where(row => row.ProviderId == provider && row.RefundCheckStatus == RefundCheckStatus.Waiting
                && row.NextRefundCheckAt <= now && (row.RefundLeaseUntil == null || row.RefundLeaseUntil <= now))
            .OrderBy(row => row.NextRefundCheckAt)
            .ThenBy(row => row.Id)
            .SkipLocked()
            .FirstOrDefaultAsync(cancellationToken);
        if (order is null)
            return null;

        var sequence = await context.Set<ManualRefundAttempt>()
            .Where(attempt => attempt.OrderId == order.Id)
            .MaxAsync(attempt => attempt.Sequence, cancellationToken);
        if (!await ReserveAsync(provider, minimumInterval, lease, cancellationToken))
            return null;
        order.ClaimRefundCheck(lease.Id, now, lease.Until);
        var reference = new ProviderRefundRequest(
            order.Id,
            sequence,
            order.CheckoutId,
            order.ProviderOrderId,
            order.Price
        );

        return new RefundCheckClaim(provider, reference, lease.Id);
    }

    public async Task<bool> ReserveAsync(
        ProviderId provider,
        TimeSpan minimumInterval,
        EventLease lease,
        CancellationToken cancellationToken
    )
    {
        var limit = await LockLimitAsync(provider, cancellationToken);
        if (limit is null)
        {
            await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForRefundChecks(provider), cancellationToken);
            limit = await LockLimitAsync(provider, cancellationToken);
        }
        var now = clock.UtcNow;
        if (limit?.AvailableAt > now || limit?.LeaseUntil > now || lease.Until <= now)
            return false;

        if (limit is null)
        {
            limit = RefundCheckLimit.Create(provider, now);
            context.Add(limit);
        }
        var reservedUntil = minimumInterval > DateTimeOffset.MaxValue - lease.Until
            ? DateTimeOffset.MaxValue : lease.Until + minimumInterval;
        limit.Claim(lease.Id, lease.Until, reservedUntil);

        return true;
    }

    public async Task<bool> CompleteAsync(
        ProviderId provider, LeaseId lease, TimeSpan delay, CancellationToken cancellationToken)
    {
        var limit = await LockLimitAsync(provider, cancellationToken);
        var now = clock.UtcNow;
        var until = delay > DateTimeOffset.MaxValue - now ? DateTimeOffset.MaxValue : now + delay;

        return limit?.Complete(lease, now, until) == true;
    }

    private Task<RefundCheckLimit?> LockLimitAsync(ProviderId provider, CancellationToken cancellationToken) =>
        context.Set<RefundCheckLimit>()
            .ForUpdate()
            .SingleOrDefaultAsync(row => row.ProviderId == provider, cancellationToken);
}
