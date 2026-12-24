using Billing.Application.Catalog;
using Billing.Application.Catalog.SetOffer;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;
using Google.Protobuf.WellKnownTypes;
using DomainAttribute = Billing.Domain.SkuAttribute;
using DomainAttributes = Billing.Domain.SkuAttributes;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class AdminOffer
{
    internal SetOfferCommand ToCommand() =>
        new(
            Billing.V1.SkuId.ToDomain(Sku),
            Common.V1.ProductId.ToDomain(ProductId),
            ToAttributes(),
            Active,
            UpdatedAt.ToUpdatedAt()
        );

    private DomainAttributes ToAttributes()
    {
        try
        {
            return new DomainAttributes([.. Attributes.Select(item => new DomainAttribute(item.Key, item.Value))]);
        }
        catch (ArgumentException)
        {
            throw "attributes".ToInvalidArgument();
        }
    }

    internal static AdminOffer From(OfferDetails offer) =>
        new()
        {
            Sku = SkuId.From(offer.Sku),
            ProductId = ProductId.From(offer.ProductId),
            Attributes =
            {
                offer.Attributes.Items.Select(item => new Billing.V1.Attribute { Key = item.Key, Value = item.Value })
            },
            Active = offer.Active,
            UpdatedAt = Timestamp.FromDateTimeOffset(offer.UpdatedAt)
        };
}
