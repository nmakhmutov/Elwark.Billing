namespace Billing.Domain.Offers;

public sealed class OfferProviderItem
{
    private OfferProviderItem()
    {
    }

    public PriceId PriceId { get; private set; }

    public ProviderId ProviderId { get; private set; }

    public ProviderItem Item { get; private set; }

    public bool Active { get; private set; }

    public int Priority { get; private set; }

    internal static OfferProviderItem Create(PriceId priceId, ProviderRoute route) =>
        new()
        {
            PriceId = priceId,
            ProviderId = route.ProviderId,
            Item = route.Item,
            Active = route.Active,
            Priority = route.Priority
        };

    internal bool Apply(ProviderRoute route)
    {
        if (Item == route.Item && Active == route.Active && Priority == route.Priority)
            return false;

        Item = route.Item;
        Active = route.Active;
        Priority = route.Priority;

        return true;
    }
}
