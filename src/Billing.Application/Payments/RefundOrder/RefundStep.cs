using Billing.Application.Providers;

namespace Billing.Application.Payments.RefundOrder;

internal closed record RefundStep
{
    public sealed record Send(IPaymentRefunds Adapter, ProviderRefundRequest Request) : RefundStep
    {
        public static Send Create(IPaymentRefunds adapter, ProviderRefundRequest request) =>
            new(adapter, request);
    }

    public sealed record Refuse(Failure Failure) : RefundStep
    {
        public static Refuse Create(Failure failure) =>
            new(failure);
    }

    public sealed record Withdrawn : RefundStep;
}
