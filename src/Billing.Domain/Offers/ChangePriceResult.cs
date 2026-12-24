namespace Billing.Domain.Offers;

public closed record ChangePriceResult
{
    public sealed record Changed : ChangePriceResult;

    public sealed record Unchanged : ChangePriceResult;

    public sealed record PriceInactive : ChangePriceResult;
}
