using Billing.Application.Catalog.ListOffers;
using Elwark.Contracts.Common.V1;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class Offer
{
    public static Offer From(ListedOffer offer) =>
        new()
        {
            ProductId = ProductId.From(offer.ProductId),
            Sku = SkuId.From(offer.Sku),
            AmountMinor = offer.Price.MinorUnits,
            Currency = offer.Price.Currency.Value,
            Attributes =
            {
                offer.Attributes.Items.Select(item => new Attribute { Key = item.Key, Value = item.Value })
            }
        };
}
