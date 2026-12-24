using Billing.Domain.Extensions;

namespace Billing.Domain.Offers;

public sealed class Offer : AggregateRoot
{
    private readonly List<OfferPrice> _prices = [];

    private Offer()
    {
    }

    public SkuId Sku { get; private set; }

    public ProductId ProductId { get; private set; }

    public SkuAttributes Attributes { get; private set; } = SkuAttributes.None;

    public bool Active { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<OfferPrice> Prices =>
        _prices.AsReadOnly();

    public static Offer Create(SkuId sku, ProductId productId, SkuAttributes attributes, DateTimeOffset now)
    {
        if (sku == default)
            throw OfferException.SkuRequired();

        if (productId == default)
            throw OfferException.ProductRequired();

        ArgumentNullException.ThrowIfNull(attributes);

        return new Offer
        {
            Sku = sku,
            ProductId = productId,
            Attributes = attributes,
            Active = true,
            UpdatedAt = now.ToStoredPrecision()
        };
    }

    public AddPriceResult AddPrice(PriceId id, Money price, Country? country, DateTimeOffset now)
    {
        if (id.IsEmpty || price.IsEmpty || country is { IsEmpty: true })
            throw OfferException.PriceRequired();

        if (_prices.Any(existing => existing.Active && existing.Country == country))
            return new AddPriceResult.ActivePriceExists();

        var changedAt = now.ToStoredPrecision();
        _prices.Add(OfferPrice.Create(id, Sku, price, country, changedAt));
        UpdatedAt = changedAt;

        return new AddPriceResult.Added();
    }

    public ChangePriceResult ChangePrice(PriceId id, Money price, DateTimeOffset now)
    {
        if (price.IsEmpty)
            throw OfferException.PriceRequired();

        var current = Find(id);
        if (!current.Active)
            return new ChangePriceResult.PriceInactive();

        if (current.Price == price)
            return new ChangePriceResult.Unchanged();

        var changedAt = now.ToStoredPrecision();
        current.ChangeTo(price, changedAt);
        UpdatedAt = changedAt;

        return new ChangePriceResult.Changed();
    }

    public void DeactivatePrice(PriceId id, DateTimeOffset now)
    {
        var current = Find(id);
        if (!current.Active)
            return;

        var changedAt = now.ToStoredPrecision();
        current.Deactivate(changedAt);
        UpdatedAt = changedAt;
    }

    public AddProviderItemResult AddProviderItem(
        PriceId priceId,
        ProviderId providerId,
        ProviderItem item,
        int priority,
        DateTimeOffset now
    )
    {
        if (providerId == default || item.IsEmpty)
            throw OfferException.ProviderItemRequired();

        var price = Find(priceId);
        if (!price.Active)
            return new AddProviderItemResult.PriceInactive();

        var changedAt = now.ToStoredPrecision();
        if (!price.TryAddProviderItem(providerId, item, priority, changedAt))
            return new AddProviderItemResult.ProviderAlreadyMapped();

        UpdatedAt = changedAt;

        return new AddProviderItemResult.Added();
    }

    public void Deactivate(DateTimeOffset now)
    {
        if (!Active)
            return;

        Active = false;
        UpdatedAt = now.ToStoredPrecision();
    }

    public OfferPrice? PriceFor(Country? country)
    {
        var listed = new ActivePrices(_prices
            .Where(price => price.Active)
            .Select(price => new ListedPrice(price.Id, price.Price, price.Country))
        ).For(country);

        return listed is null ? null : Find(listed.Id);
    }

    private OfferPrice Find(PriceId id) =>
        _prices.SingleOrDefault(price => price.Id == id) ?? throw OfferException.PriceMissing();
}
