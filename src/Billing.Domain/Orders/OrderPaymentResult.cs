namespace Billing.Domain.Orders;

public closed record OrderPaymentResult
{
    public sealed record Paid : OrderPaymentResult;

    public sealed record AlreadyPaid : OrderPaymentResult;

    public sealed record AlreadyReversed : OrderPaymentResult;
}
