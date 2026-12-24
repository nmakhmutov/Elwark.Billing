namespace Billing.Domain.Orders;

public closed record OrderDeclineResult
{
    public sealed record Declined : OrderDeclineResult;

    public sealed record AlreadyDeclined : OrderDeclineResult;

    public sealed record AlreadyPaid : OrderDeclineResult;

    public sealed record AlreadyReversed : OrderDeclineResult;
}
