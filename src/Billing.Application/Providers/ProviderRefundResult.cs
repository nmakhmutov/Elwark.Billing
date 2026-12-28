namespace Billing.Application.Providers;

public closed record ProviderRefundResult
{
    public sealed record Accepted(ProviderRefundObservation.Confirmed? Evidence) : ProviderRefundResult
    {
        public static Accepted Create(ProviderRefundObservation.Confirmed? evidence) => new(evidence);
    }

    public sealed record Rejected(ProviderRefundObservation.Rejected Evidence) : ProviderRefundResult
    {
        public static Rejected Create(ProviderRefundObservation.Rejected evidence) => new(evidence);
    }

    public sealed record Uncertain : ProviderRefundResult;
}
