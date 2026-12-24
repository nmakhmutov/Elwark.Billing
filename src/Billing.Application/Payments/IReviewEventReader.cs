using Billing.Domain;

namespace Billing.Application.Payments;

public interface IReviewEventReader
{
    Task<IReadOnlyList<ReviewEventDetails>> ListAsync(
        ReviewReason? reason,
        EventId? after,
        int count,
        CancellationToken cancellationToken
    );
}

public sealed record ReviewEventDetails(
    EventId? Id,
    ProviderId? ProviderId,
    ProviderEventKind Kind,
    ReviewReason? Reason,
    ProviderOrderId? ProviderOrderId,
    CheckoutId? CheckoutId,
    OrderId? OrderId,
    long? AmountMinor,
    Currency? Currency,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? SetAsideAt
);
