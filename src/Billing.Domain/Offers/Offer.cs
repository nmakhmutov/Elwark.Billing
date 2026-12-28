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

    public bool CanBeDeleted =>
        _prices.IsEmpty;

    public ReviseOfferResult Revise(ProductId productId, SkuAttributes attributes, bool active, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        if (productId != ProductId)
            return new ReviseOfferResult.ProductImmutable();

        if (Attributes.Equals(attributes) && Active == active)
            return new ReviseOfferResult.Unchanged();

        var changedAt = NextUpdateAt(now);
        Attributes = attributes;
        Active = active;
        UpdatedAt = changedAt;

        return new ReviseOfferResult.Revised();
    }

    public SetPriceResult SetPrice(
        PriceId id,
        Money price,
        Country? country,
        bool active,
        IReadOnlyList<ProviderRoute> routes,
        DateTimeOffset now
    )
    {
        if (id.IsEmpty || price.IsEmpty || country is { IsEmpty: true })
            throw OfferException.PriceRequired();

        if (routes.Any(route => route.ProviderId == default || route.Item.IsEmpty))
            throw OfferException.ProviderItemRequired();

        if (routes.DistinctBy(route => route.ProviderId).Count() != routes.Count)
            throw OfferException.ProviderRepeated();

        if (active && _prices.Any(other => other.Id != id && other.Active && other.Country == country))
            return new SetPriceResult.ActivePriceExists();

        var current = _prices.SingleOrDefault(existing => existing.Id == id);
        var changedAt = NextUpdateAt(now, current);
        if (current is null)
        {
            var added = OfferPrice.Create(id, Sku, price, country, changedAt);
            added.Apply(price, country, active, routes, changedAt);
            _prices.Add(added);
            UpdatedAt = changedAt;

            return new SetPriceResult.Added();
        }

        if (!current.Apply(price, country, active, routes, changedAt))
            return new SetPriceResult.Unchanged();

        UpdatedAt = changedAt;

        return new SetPriceResult.Changed();
    }

    public RemovePriceResult RemovePrice(PriceId id, DateTimeOffset now)
    {
        var current = _prices.SingleOrDefault(price => price.Id == id);
        if (current is null)
            return new RemovePriceResult.Missing();

        var changedAt = NextUpdateAt(now, current);
        _prices.Remove(current);
        UpdatedAt = changedAt;

        return RemovePriceResult.Removed.Create(current);
    }

    public AddPriceResult AddPrice(PriceId id, Money price, Country? country, DateTimeOffset now)
    {
        if (id.IsEmpty || price.IsEmpty || country is { IsEmpty: true })
            throw OfferException.PriceRequired();

        if (_prices.Any(existing => existing.Active && existing.Country == country))
            return new AddPriceResult.ActivePriceExists();

        var changedAt = NextUpdateAt(now);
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

        var changedAt = NextUpdateAt(now, current);
        current.ChangeTo(price, changedAt);
        UpdatedAt = changedAt;

        return new ChangePriceResult.Changed();
    }

    public void DeactivatePrice(PriceId id, DateTimeOffset now)
    {
        var current = Find(id);
        if (!current.Active)
            return;

        var changedAt = NextUpdateAt(now, current);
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

        var changedAt = NextUpdateAt(now, price);
        if (!price.TryAddProviderItem(providerId, item, priority, changedAt))
            return new AddProviderItemResult.ProviderAlreadyMapped();

        UpdatedAt = changedAt;

        return new AddProviderItemResult.Added();
    }

    public void Deactivate(DateTimeOffset now)
    {
        if (!Active)
            return;

        var changedAt = NextUpdateAt(now);
        Active = false;
        UpdatedAt = changedAt;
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

    private DateTimeOffset NextUpdateAt(DateTimeOffset now, OfferPrice? price = null)
    {
        var previous = price is not null && price.UpdatedAt > UpdatedAt ? price.UpdatedAt : UpdatedAt;
        var storedTime = now.ToStoredPrecision();

        return storedTime > previous ? storedTime : previous.AddMicroseconds(1);
    }
}
