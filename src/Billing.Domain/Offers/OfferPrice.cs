namespace Billing.Domain.Offers;

public sealed class OfferPrice
{
    private readonly List<OfferProviderItem> _providerItems = [];

    private OfferPrice()
    {
    }

    public PriceId Id { get; private set; }

    public SkuId Sku { get; private set; }

    public Money Price { get; private set; }

    public Country? Country { get; private set; }

    public bool Active { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<OfferProviderItem> ProviderItems =>
        _providerItems.AsReadOnly();

    internal static OfferPrice Create(PriceId id, SkuId sku, Money price, Country? country, DateTimeOffset now) =>
        new()
        {
            Id = id,
            Sku = sku,
            Price = price,
            Country = country,
            Active = true,
            UpdatedAt = now
        };

    internal void ChangeTo(Money price, DateTimeOffset now)
    {
        Price = price;
        UpdatedAt = now;
    }

    internal void Deactivate(DateTimeOffset now)
    {
        Active = false;
        UpdatedAt = now;
    }

    internal bool TryAddProviderItem(ProviderId providerId, ProviderItem item, int priority, DateTimeOffset now)
    {
        if (_providerItems.Any(existing => existing.ProviderId == providerId))
            return false;

        _providerItems.Add(OfferProviderItem.Create(Id, providerId, item, priority));
        UpdatedAt = now;

        return true;
    }
}
