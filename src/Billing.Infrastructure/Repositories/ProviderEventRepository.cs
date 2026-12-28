using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class ProviderEventRepository(BillingDbContext context) : IProviderEventRepository
{
    public Task<bool> ExistsAsync(
        ProviderId provider,
        ProviderEventId eventId,
        CancellationToken cancellationToken
    ) =>
        context.Set<ProviderEventRow>()
            .AnyAsync(row => row.ProviderId == provider && row.ProviderEventId == eventId, cancellationToken);

    public Task<int?> FindRefundSequenceAsync(EventId id, CancellationToken cancellationToken) =>
        context.Set<ProviderEventRow>()
            .Where(row => row.Id == id)
            .Select(row => row.RefundSequence)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task LockEventAsync(ProviderId provider, ProviderEventId id, CancellationToken cancellationToken) =>
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForProviderEvent(provider, id), cancellationToken);

    public async Task<RefundEventStage> StageRefundAsync(
        ProviderId provider,
        PaymentNotification.Reversed reversal,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await LockEventAsync(provider, reversal.EventId, cancellationToken);
        var existing = await context.Set<ProviderEventRow>()
            .SingleOrDefaultAsync(row => row.ProviderId == provider && row.ProviderEventId == reversal.EventId,
                cancellationToken);
        if (existing is null)
        {
            Add(EventId.New(), provider, reversal, now);

            return RefundEventStage.Queued;
        }

        var matches = existing.Kind == ProviderEventKind.Refunded && existing.ProviderOrderId == reversal.OrderId
            && existing.AmountMinor == reversal.Amount.MinorUnits && existing.Currency == reversal.Amount.Currency
            && (existing.CheckoutId == null || existing.CheckoutId == reversal.CheckoutId)
            && (existing.RefundSequence == null || existing.RefundSequence == reversal.RefundSequence)
            && existing.Status is ProviderEventStatus.Pending or ProviderEventStatus.Held or ProviderEventStatus.Processed;
        if (matches && reversal.RefundSequence is { } sequence)
            existing.LinkRefund(sequence);

        return !matches ? RefundEventStage.Conflict
            : existing.Status == ProviderEventStatus.Processed ? RefundEventStage.Processed : RefundEventStage.Queued;
    }

    public Task<bool> HasUnsettledReversalAsync(ProviderId provider, ProviderOrderId payment, CheckoutId checkout, CancellationToken cancellationToken) =>
        context.Set<ProviderEventRow>()
            .AnyAsync(row => row.ProviderId == provider && (row.ProviderOrderId == payment || row.CheckoutId == checkout)
                && (row.Kind == ProviderEventKind.Refunded || row.Kind == ProviderEventKind.ChargedBack)
                && row.Status != ProviderEventStatus.Processed, cancellationToken);

    public Task<bool> IsRejectionAsync(ProviderId provider, ProviderEventId id, CancellationToken cancellationToken) =>
        RejectedProofs().AnyAsync(item => item.Provider == provider && item.ConfirmationId == id, cancellationToken);

    public Task<bool> ConflictsWithRejectionAsync(EventId id, CancellationToken cancellationToken)
    {
        var rejections = RejectedProofs();

        return context.Set<ProviderEventRow>()
            .Where(row => row.Id == id)
            .AnyAsync(row => rejections.Any(item => item.Provider == row.ProviderId
                && item.ConfirmationId == row.ProviderEventId), cancellationToken);
    }

    private IQueryable<RejectedProof> RejectedProofs() =>
        context.Set<Order>()
            .SelectMany(
                order => order.ManualRefundAttempts,
                (order, attempt) => new { order.ProviderId, Attempt = attempt }
            )
            .Where(row => row.Attempt.Outcome == ManualRefundOutcome.Rejected && row.Attempt.ConfirmationId != null)
            .Select(row => new RejectedProof
            {
                Provider = row.ProviderId,
                ConfirmationId = row.Attempt.ConfirmationId!.Value
            });

    private sealed record RejectedProof
    {
        public required ProviderId Provider { get; init; }

        public required ProviderEventId ConfirmationId { get; init; }
    }

    public void AddConflict(EventId id, ProviderId provider, PaymentNotification notification, DateTimeOffset now) =>
        context.Add(ProviderEventRow.Conflict(id, provider, notification, now));

    public Task<bool> IsConfirmationInUseAsync(
        ProviderId provider,
        ProviderEventId confirmationId,
        OrderId order,
        int sequence,
        CancellationToken cancellationToken
    ) =>
        context.Set<Order>()
            .Where(item => item.ProviderId == provider)
            .SelectMany(item => item.ManualRefundAttempts)
            .AnyAsync(item => item.ConfirmationId == confirmationId
                && (item.OrderId != order || item.Sequence != sequence), cancellationToken);

    public Task<bool> HasOtherReversalAsync(
        ProviderId provider,
        ProviderOrderId payment,
        CheckoutId checkout,
        ProviderEventId except,
        CancellationToken cancellationToken
    ) =>
        context.Set<ProviderEventRow>()
            .AnyAsync(row => row.ProviderId == provider
                && row.ProviderEventId != except
                && (row.ProviderOrderId == payment || row.CheckoutId == checkout)
                && (row.Kind == ProviderEventKind.Refunded || row.Kind == ProviderEventKind.ChargedBack),
                cancellationToken);

    public void Add(EventId id, ProviderId provider, PaymentNotification notification, DateTimeOffset now) =>
        context.Add(ProviderEventRow.From(id, provider, notification, now));

    public Task<ClaimedProviderEvents> ClaimAsync(
        ProviderId provider,
        ProviderEventId eventId,
        EventLease lease,
        CancellationToken cancellationToken
    )
    {
        var due = Due(lease.Now)
            .Where(row => row.ProviderId == provider && row.ProviderEventId == eventId);

        return ClaimAsync(due, lease, cancellationToken);
    }

    public Task<ClaimedProviderEvents> ClaimDueAsync(
        EventLease lease,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var due = Due(lease.Now)
            .OrderBy(row => row.NextAttemptAt)
            .ThenBy(row => row.Id)
            .Take(limit);

        return ClaimAsync(due, lease, cancellationToken);
    }

    public async Task<bool> ResolveAsync(
        EventId id,
        LeaseId lease,
        EventResolution resolution,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var (status, reason) = StatusOf(resolution);
        var resolved = await Owned(id, lease, now)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.Status, status)
                    .SetProperty(row => row.ReviewReason, reason)
                    .SetProperty(row => row.ProcessedAt, now)
                    .SetProperty(row => row.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );

        return resolved == 1;
    }

    public async Task RescheduleAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken
    ) =>
        await context.Set<ProviderEventRow>()
            .Where(row => row.Id == id && row.LeaseId == lease && row.Status == ProviderEventStatus.Pending)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.Attempts, row => row.Attempts + 1)
                    .SetProperty(row => row.NextAttemptAt, nextAttemptAt)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );

    public Task<ProviderEventState?> FindStateAsync(EventId id, CancellationToken cancellationToken) =>
        ReadStateAsync(context.Set<ProviderEventRow>(), id, cancellationToken);

    public Task<ProviderEventState?> LockStateAsync(EventId id, CancellationToken cancellationToken) =>
        ReadStateAsync(context.Set<ProviderEventRow>().ForUpdate(), id, cancellationToken);

    private static Task<ProviderEventState?> ReadStateAsync(
        IQueryable<ProviderEventRow> rows,
        EventId id,
        CancellationToken cancellationToken
    ) =>
        rows
            .Where(row => row.Id == id)
            .Select(row => new ProviderEventState(
                row.Status,
                row.ReviewReason,
                row.ProcessedAt >= ReadableTimestamps.Earliest && row.ProcessedAt <= ReadableTimestamps.Latest
                    ? row.ProcessedAt
                    : null
            ))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> ReturnToQueueAsync(
        EventId id,
        DateTimeOffset setAsideAt,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var returned = await context.Set<ProviderEventRow>()
            .Where(row => row.Id == id && row.Status == ProviderEventStatus.Review && row.ProcessedAt == setAsideAt)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.Status, ProviderEventStatus.Pending)
                    .SetProperty(row => row.ReviewReason, (ReviewReason?)null)
                    .SetProperty(row => row.ProcessedAt, (DateTimeOffset?)null)
                    .SetProperty(row => row.Attempts, 0)
                    .SetProperty(row => row.NextAttemptAt, now)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );

        return returned == 1;
    }

    public async Task<IReadOnlyList<RecordedReversal>> FindOpenReversalsAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    )
    {
        var rows = await context.Set<ProviderEventRow>()
            .AsNoTracking()
            .Where(row => row.ProviderId == provider && row.ProviderOrderId == orderId)
            .Where(row => row.Kind == ProviderEventKind.Refunded || row.Kind == ProviderEventKind.ChargedBack)
            .Where(row => row.Status == ProviderEventStatus.Pending
                || row.Status == ProviderEventStatus.Held
                || row.Status == ProviderEventStatus.Review
                && (row.ReviewReason == ReviewReason.PaymentNotReceived
                    || row.ReviewReason == ReviewReason.RetriesExhausted))
            .OrderBy(row => row.ReceivedAt)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new RecordedReversal(row.Id, (PaymentNotification.Reversed)row.ToNotification()))
            .ToArray();
    }

    public async Task ResolveReversalsAsync(
        IReadOnlyList<EventId> ids,
        EventResolution resolution,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var (status, reason) = StatusOf(resolution);
        await context.Set<ProviderEventRow>()
            .Where(row => ids.Contains(row.Id))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.Status, status)
                    .SetProperty(row => row.ReviewReason, reason)
                    .SetProperty(row => row.ProcessedAt, now)
                    .SetProperty(row => row.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(row => row.LeaseId, (LeaseId?)null),
                cancellationToken
            );
    }

    public async Task<IReadOnlyList<EventId>> ExpireHeldAsync(
        DateTimeOffset receivedUntil,
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var ids = await context.Set<ProviderEventRow>()
            .Where(row => row.Status == ProviderEventStatus.Held && row.ReceivedAt <= receivedUntil)
            .OrderBy(row => row.ReceivedAt)
            .ThenBy(row => row.Id)
            .Take(limit)
            .Select(row => row.Id)
            .SkipLocked()
            .ToListAsync(cancellationToken);
        if (ids.IsNotEmpty)
        {
            var expired = EventResolution.SetAside.Create(ReviewReason.PaymentNotReceived);
            await ResolveReversalsAsync(ids, expired, now, cancellationToken);
        }

        return ids;
    }

    private static (ProviderEventStatus Status, ReviewReason? Reason) StatusOf(EventResolution resolution) =>
        resolution switch
        {
            EventResolution.Processed => (ProviderEventStatus.Processed, null),
            EventResolution.Held => (ProviderEventStatus.Held, null),
            EventResolution.SetAside aside => (ProviderEventStatus.Review, aside.Reason)
        };

    private IQueryable<ProviderEventRow> Due(DateTimeOffset now) =>
        context.Set<ProviderEventRow>()
            .Where(row => row.Status == ProviderEventStatus.Pending && row.NextAttemptAt <= now);

    private IQueryable<ProviderEventRow> Owned(EventId id, LeaseId lease, DateTimeOffset now) =>
        context.Set<ProviderEventRow>()
            .Where(row => row.Id == id && row.LeaseId == lease && row.NextAttemptAt > now);

    private async Task<ClaimedProviderEvents> ClaimAsync(
        IQueryable<ProviderEventRow> due,
        EventLease lease,
        CancellationToken cancellationToken
    )
    {
        var ids = await due
            .Select(row => row.Id)
            .SkipLocked()
            .ToListAsync(cancellationToken);
        if (ids.IsEmpty)
            return new ClaimedProviderEvents([], []);

        await context.Set<ProviderEventRow>()
            .Where(row => ids.Contains(row.Id))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.LeaseId, lease.Id)
                    .SetProperty(row => row.NextAttemptAt, lease.Until),
                cancellationToken
            );
        var ordered = await context.Set<ProviderEventRow>()
            .Where(row => ids.Contains(row.Id))
            .OrderBy(row => row.ReceivedAt)
            .ThenBy(row => row.Id)
            .Select(row => row.Id)
            .ToListAsync(cancellationToken);
        var readable = new List<ClaimedProviderEvent>(ordered.Count);
        var unreadable = new List<EventId>();
        foreach (var id in ordered)
        {
            var claim = await ReadClaimAsync(id, cancellationToken);
            if (claim is null)
                unreadable.Add(id);
            else
                readable.Add(claim);
        }

        if (unreadable.IsNotEmpty)
        {
            var aside = EventResolution.SetAside.Create(ReviewReason.Unreadable);
            await ResolveReversalsAsync(unreadable, aside, lease.Now, cancellationToken);
        }

        return new ClaimedProviderEvents(readable, unreadable);
    }

    private async Task<ClaimedProviderEvent?> ReadClaimAsync(EventId id, CancellationToken cancellationToken)
    {
        try
        {
            var row = await context.Set<ProviderEventRow>()
                .AsNoTracking()
                .SingleAsync(candidate => candidate.Id == id, cancellationToken);

            return new ClaimedProviderEvent(row.Id, row.ProviderId, row.ToNotification(), row.Attempts);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }
}
