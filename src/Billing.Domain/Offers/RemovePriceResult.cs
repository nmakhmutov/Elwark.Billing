namespace Billing.Domain.Offers;

public closed record RemovePriceResult
{
    public sealed record Removed(OfferPrice Price) : RemovePriceResult
    {
        public static Removed Create(OfferPrice price) =>
            new(price);
    }

    public sealed record Missing : RemovePriceResult;
}
