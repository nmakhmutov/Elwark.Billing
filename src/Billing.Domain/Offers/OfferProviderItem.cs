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

    internal static OfferProviderItem Create(PriceId priceId, ProviderId providerId, ProviderItem item, int priority) =>
        new()
        {
            PriceId = priceId,
            ProviderId = providerId,
            Item = item,
            Active = true,
            Priority = priority
        };
}
