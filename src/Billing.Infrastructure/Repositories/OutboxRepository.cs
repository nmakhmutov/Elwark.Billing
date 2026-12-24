using System.Text.Json;
using Billing.Application.Delivery;
using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using EventId = Billing.Domain.EventId;

namespace Billing.Infrastructure.Repositories;

internal sealed class OutboxRepository(BillingDbContext context) : IOutboxRepository
{
    public async Task<ClaimedBillingEvents> ClaimDueAsync(
        ProductId product,
        EventLease lease,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var ids = await context.Set<OutboxRow>()
            .Where(row => row.ProductId == product && row.NextAttemptAt <= lease.Now)
            .Where(row => !context.Set<OutboxRow>()
                .Any(earlier => earlier.OrderId == row.OrderId && earlier.Sequence < row.Sequence))
            .OrderBy(row => row.NextAttemptAt)
            .ThenBy(row => row.Sequence)
            .Take(limit)
            .Select(row => row.Id)
            .SkipLocked()
            .ToListAsync(cancellationToken);
        if (ids.IsEmpty)
            return new ClaimedBillingEvents([], []);

        await context.Set<OutboxRow>()
            .Where(row => ids.Contains(row.Id))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.LeaseId, lease.Id)
                    .SetProperty(row => row.NextAttemptAt, lease.Until),
                cancellationToken
            );
        var claimed = await context.Set<OutboxRow>()
            .Where(row => ids.Contains(row.Id))
            .OrderBy(row => row.Sequence)
            .Select(row => new { row.Id, row.OrderId, row.Attempts })
            .ToListAsync(cancellationToken);
        var readable = new List<ClaimedBillingEvent>(claimed.Count);
        var unreadable = new List<UnreadableBillingEvent>();
        foreach (var row in claimed)
        {
            var billingEvent = await ReadEventAsync(row.Id, cancellationToken);
            if (billingEvent is null)
                unreadable.Add(new UnreadableBillingEvent(row.Id, row.OrderId, row.Attempts));
            else
                readable.Add(new ClaimedBillingEvent(product, billingEvent, row.Attempts));
        }

        return new ClaimedBillingEvents(readable, unreadable);
    }

    public async Task<bool> RemoveAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var removed = await Owned(id, lease, now)
            .ExecuteDeleteAsync(cancellationToken);

        return removed == 1;
    }

    public async Task<bool> RescheduleAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset now,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken
    )
    {
        var rescheduled = await Owned(id, lease, now)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.Attempts, row => row.Attempts + 1)
                    .SetProperty(row => row.NextAttemptAt, nextAttemptAt)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );

        return rescheduled == 1;
    }

    public async Task<bool> ReleaseAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var released = await Owned(id, lease, now)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.NextAttemptAt, now)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );

        return released == 1;
    }

    private IQueryable<OutboxRow> Owned(EventId id, LeaseId lease, DateTimeOffset now) =>
        context.Set<OutboxRow>()
            .Where(row => row.Id == id && row.LeaseId == lease && row.NextAttemptAt > now);

    private async Task<BillingEvent?> ReadEventAsync(EventId id, CancellationToken cancellationToken)
    {
        try
        {
            var row = await context.Set<OutboxRow>()
                .AsNoTracking()
                .SingleAsync(candidate => candidate.Id == id, cancellationToken);

            return row.ToEvent();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or FormatException or InvalidCastException or OverflowException or JsonException
            or NotSupportedException or NullReferenceException)
        {
            return null;
        }
    }
}
