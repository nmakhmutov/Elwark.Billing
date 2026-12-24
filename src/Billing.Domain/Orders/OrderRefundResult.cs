namespace Billing.Domain.Orders;

public closed record OrderRefundResult
{
    public sealed record Requested : OrderRefundResult;

    public sealed record Outstanding : OrderRefundResult;

    public sealed record NotPaid : OrderRefundResult;

    public sealed record AlreadyReversed : OrderRefundResult;
}
