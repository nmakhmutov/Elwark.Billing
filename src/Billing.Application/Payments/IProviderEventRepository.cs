using Billing.Domain;

namespace Billing.Application.Payments;

public interface IProviderEventRepository
{
    Task<bool> ExistsAsync(ProviderId provider, ProviderEventId eventId, CancellationToken cancellationToken);

    void Add(EventId id, ProviderId provider, PaymentNotification notification, DateTimeOffset now);

    Task<ClaimedProviderEvents> ClaimAsync(
        ProviderId provider,
        ProviderEventId eventId,
        EventLease lease,
        CancellationToken cancellationToken
    );

    Task<ClaimedProviderEvents> ClaimDueAsync(
        EventLease lease,
        int limit,
        CancellationToken cancellationToken
    );

    Task<bool> ResolveAsync(
        EventId id,
        LeaseId lease,
        EventResolution resolution,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task RescheduleAsync(EventId id, LeaseId lease, DateTimeOffset nextAttemptAt, CancellationToken cancellationToken);

    Task<ProviderEventState?> FindStateAsync(EventId id, CancellationToken cancellationToken);

    Task<bool> ReturnToQueueAsync(
        EventId id,
        DateTimeOffset setAsideAt,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<RecordedReversal>> FindOpenReversalsAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    );

    Task ResolveReversalsAsync(
        IReadOnlyList<EventId> ids,
        EventResolution resolution,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<EventId>> ExpireHeldAsync(
        DateTimeOffset receivedUntil,
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken
    );
}
