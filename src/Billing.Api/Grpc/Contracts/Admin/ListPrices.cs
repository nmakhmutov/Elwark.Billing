using Billing.Application;
using Billing.Application.Catalog;
using Billing.Application.Catalog.ListPrices;
using Elwark.Contracts.Common.V1;
using DomainProviderItem = Billing.Domain.ProviderItem;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListPricesRequest
{
    internal ListPricesQuery ToQuery() =>
        new(
            new PriceFilter(
                Sku is null ? null : Billing.V1.SkuId.ToDomain(Sku),
                ProviderId is null ? null : V1.ProviderId.ToDomain(ProviderId),
                ToProviderItem(),
                HasActive ? Active : null
            ),
            PageRequest.ToDomain(Page)
        );

    private DomainProviderItem? ToProviderItem()
    {
        if (!HasProviderItem)
            return null;

        return DomainProviderItem.TryParse(ProviderItem, out var item)
            ? item
            : throw "provider_item".ToInvalidArgument();
    }
}

public sealed partial class ListPricesResponse
{
    internal static ListPricesResponse From(PagedList<PriceDetails> page, PageWindow window)
    {
        var response = new ListPricesResponse
        {
            Prices = { page.Items.Select(OfferPrice.From) }
        };
        if (page.HasMore && PageRequest.NextTokenAfter(window) is { } token)
            response.NextToken = token;

        return response;
    }
}
