using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Application.Providers;

public interface IPaymentRefundStatus
{
    ProviderId Id { get; }

    TimeSpan MinimumInterval { get; }

    Task<ProviderRefundObservation> ReadAsync(ProviderRefundRequest request, CancellationToken cancellationToken);
}

public closed record ProviderRefundObservation
{
    public sealed record Pending : ProviderRefundObservation;

    public sealed record NotFound : ProviderRefundObservation;

    public sealed record Unavailable : ProviderRefundObservation;

    public sealed record Throttled(TimeSpan RetryAfter) : ProviderRefundObservation;

    public sealed record Confirmed(
        ProviderId Provider,
        ProviderRefundRequest Reference,
        ProviderEventId EventId,
        ReversalReason Reason
    ) : ProviderRefundObservation;

    public sealed record Rejected(
        ProviderId Provider,
        ProviderRefundRequest Reference,
        ProviderEventId? EventId = null
    ) : ProviderRefundObservation;
}
