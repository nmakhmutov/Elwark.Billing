namespace Billing.Domain.Checkouts;

public closed record CheckoutDeclineResult
{
    public sealed record Declined : CheckoutDeclineResult;

    public sealed record Ignored : CheckoutDeclineResult;

    public sealed record Mismatch : CheckoutDeclineResult;
}
