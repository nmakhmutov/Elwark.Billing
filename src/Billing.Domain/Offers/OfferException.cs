namespace Billing.Domain.Offers;

public sealed class OfferException : DomainException
{
    private OfferException(string code, string message)
        : base(code, message)
    {
    }

    public static OfferException SkuRequired() =>
        new(nameof(SkuRequired), "An offer requires a SKU.");

    public static OfferException ProductRequired() =>
        new(nameof(ProductRequired), "An offer requires a product.");

    public static OfferException PriceRequired() =>
        new(nameof(PriceRequired), "A price requires an identifier and an amount.");

    public static OfferException PriceMissing() =>
        new(nameof(PriceMissing), "The offer has no such price.");

    public static OfferException ProviderRepeated() =>
        new(nameof(ProviderRepeated), "A price lists a provider once.");

    public static OfferException ProviderItemRequired() =>
        new(nameof(ProviderItemRequired), "A provider item requires a provider and an item.");
}
