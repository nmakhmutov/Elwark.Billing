namespace Billing.Domain.Orders;

public closed record OrderRefundWithdrawalResult
{
    public sealed record Withdrawn : OrderRefundWithdrawalResult;

    public sealed record NotRequested : OrderRefundWithdrawalResult;
}
