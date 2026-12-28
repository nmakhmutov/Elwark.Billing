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

internal sealed class OutboxRepository(BillingDbContext context, TimeProvider clock) : IOutboxRepository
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
        var readable = new List<ClaimedBillingEvent>(ids.Count);
        var unreadable = new List<UnreadableBillingEvent>();
        List<OutboxRow>? rows;
        try
        {
            rows = await context.Set<OutboxRow>()
                .AsNoTracking()
                .Where(row => ids.Contains(row.Id))
                .OrderBy(row => row.Sequence)
                .ToListAsync(cancellationToken);
        }
        catch (Exception exception) when (IsPayloadFormatError(exception))
        {
            rows = null;
        }

        if (rows is not null)
        {
            foreach (var row in rows)
                AddClaim(product, row.Id, row.OrderId, row.Attempts, TryConvert(row), readable, unreadable);
        }
        else
        {
            var metadata = await context.Set<OutboxRow>()
                .Where(row => ids.Contains(row.Id))
                .OrderBy(row => row.Sequence)
                .Select(row => new { row.Id, row.OrderId, row.Attempts })
                .ToListAsync(cancellationToken);
            foreach (var row in metadata)
            {
                var billingEvent = await ReadEventAsync(row.Id, cancellationToken);
                AddClaim(product, row.Id, row.OrderId, row.Attempts, billingEvent, readable, unreadable);
            }
        }

        return new ClaimedBillingEvents(readable, unreadable);
    }

    public async Task<IReadOnlyList<EventId>> RetainedAsync(
        IReadOnlyList<EventId> ids,
        LeaseId lease,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var retained = await context.Set<OutboxRow>()
            .Where(row => ids.Contains(row.Id) && row.LeaseId == lease && row.NextAttemptAt > now)
            .Select(row => row.Id)
            .ToListAsync(cancellationToken);

        return retained;
    }

    public async Task<bool> RemoveAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (!await LockOwnedAsync(id, lease, now, cancellationToken)) return false;

        var removed = await Owned(id, lease, now > clock.UtcNow ? now : clock.UtcNow)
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
        if (!await LockOwnedAsync(id, lease, now, cancellationToken)) return false;

        var rescheduled = await Owned(id, lease, now > clock.UtcNow ? now : clock.UtcNow)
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
        if (!await LockOwnedAsync(id, lease, now, cancellationToken)) return false;

        var released = await Owned(id, lease, now > clock.UtcNow ? now : clock.UtcNow)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.NextAttemptAt, now)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );

        return released == 1;
    }

    private async Task<bool> LockOwnedAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var row = await context.Set<OutboxRow>()
            .ForUpdate()
            .Where(item => item.Id == id && item.LeaseId == lease)
            .Select(item => new { item.NextAttemptAt })
            .SingleOrDefaultAsync(cancellationToken);

        return row is not null && row.NextAttemptAt > now && row.NextAttemptAt > clock.UtcNow;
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

            return TryConvert(row);
        }
        catch (Exception exception) when (IsPayloadFormatError(exception))
        {
            return null;
        }
    }
    private static BillingEvent? TryConvert(OutboxRow row)
    {
        try
        {
            return row.ToEvent();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or FormatException or InvalidCastException or OverflowException or NullReferenceException)
        {
            return null;
        }
    }

    private static bool IsPayloadFormatError(Exception exception) =>
        exception is JsonException or NotSupportedException
        || exception is InvalidCastException { InnerException: { } inner } && IsPayloadFormatError(inner);

    private static void AddClaim(
        ProductId product,
        EventId id,
        OrderId order,
        int attempts,
        BillingEvent? billingEvent,
        List<ClaimedBillingEvent> readable,
        List<UnreadableBillingEvent> unreadable
    )
    {
        if (billingEvent is null)
            unreadable.Add(new UnreadableBillingEvent(id, order, attempts));
        else
            readable.Add(new ClaimedBillingEvent(product, billingEvent, attempts));
    }
}
