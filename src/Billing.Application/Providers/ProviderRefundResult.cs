using Billing.Application.Payments;

namespace Billing.Application.Providers;

public closed record ProviderRefundResult
{
    public sealed record Accepted(PaymentNotification? Notification) : ProviderRefundResult
    {
        public static Accepted Create(PaymentNotification? notification) =>
            new(notification);
    }

    public sealed record Rejected : ProviderRefundResult;

    public sealed record Uncertain : ProviderRefundResult;
}
