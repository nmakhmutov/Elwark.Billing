using Billing.Application.Payments;
using Billing.Domain;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Delivery;

public interface IOutboxRepository
{
    Task<ClaimedBillingEvents> ClaimDueAsync(
        ProductId product,
        EventLease lease,
        int limit,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<EventId>> RetainedAsync(
        IReadOnlyList<EventId> ids,
        LeaseId lease,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<bool> RemoveAsync(EventId id, LeaseId lease, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> RescheduleAsync(
        EventId id,
        LeaseId lease,
        DateTimeOffset now,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken
    );

    Task<bool> ReleaseAsync(EventId id, LeaseId lease, DateTimeOffset now, CancellationToken cancellationToken);
}
