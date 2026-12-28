using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Application.Payments.RefundChecks;

public interface IRefundCheckRepository
{
    Task<RefundCheckClaim?> ClaimAsync(
        ProviderId provider,
        TimeSpan minimumInterval,
        EventLease lease,
        CancellationToken cancellationToken
    );

    Task<bool> ReserveAsync(
        ProviderId provider,
        TimeSpan minimumInterval,
        EventLease lease,
        CancellationToken cancellationToken
    );

    Task<bool> CompleteAsync(
        ProviderId provider, LeaseId lease, TimeSpan delay, CancellationToken cancellationToken);
}

public sealed record RefundCheckClaim(ProviderId Provider, ProviderRefundRequest Request, LeaseId Lease);

public interface IRefundReviewReader
{
    Task<IReadOnlyList<RefundReviewItem>> ListAsync(
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken,
        RefundReviewCursor? after = null
    );
}

public sealed record RefundReviewCursor(DateTimeOffset RequestedAt, OrderId OrderId);

public sealed record RefundAttemptReference(OrderId OrderId, int Sequence, DateTimeOffset UpdatedAt);

public sealed record RefundReviewItem(
    OrderId OrderId,
    ProviderId Provider,
    ProviderOrderId Payment,
    Money Amount,
    DateTimeOffset RequestedAt,
    RefundCheckStatus Status,
    RefundReviewReason? Reason,
    DateTimeOffset? NextCheckAt,
    DateTimeOffset? LastCheckAt,
    int Sequence,
    ManualRefundOutcome Outcome,
    DateTimeOffset UpdatedAt
);
