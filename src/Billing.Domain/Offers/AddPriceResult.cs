namespace Billing.Domain.Offers;

public closed record AddPriceResult
{
    public sealed record Added : AddPriceResult;

    public sealed record ActivePriceExists : AddPriceResult;
}
