namespace Billing.Domain.Offers;

public closed record SetPriceResult
{
    public sealed record Added : SetPriceResult;

    public sealed record Changed : SetPriceResult;

    public sealed record Unchanged : SetPriceResult;

    public sealed record ActivePriceExists : SetPriceResult;
}
