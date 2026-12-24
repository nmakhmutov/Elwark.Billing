using Billing.Application;
using Billing.Application.Catalog;
using Billing.Application.Catalog.ListManagedOffers;
using Elwark.Contracts.Common.V1;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListOffersRequest
{
    internal ListManagedOffersQuery ToQuery() =>
        new(PageRequest.ToDomain(Page));
}

public sealed partial class ListOffersResponse
{
    internal static ListOffersResponse From(PagedList<OfferDetails> page, PageWindow window)
    {
        var response = new ListOffersResponse
        {
            Offers = { page.Items.Select(AdminOffer.From) }
        };
        if (page.HasMore && PageRequest.NextTokenAfter(window) is { } token)
            response.NextToken = token;

        return response;
    }
}
