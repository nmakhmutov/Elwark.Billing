using Billing.Application;
using Billing.Application.Catalog.ListOffers;
using Elwark.Contracts.Common.V1;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class ListOffersResponse
{
    internal static ListOffersResponse From(OfferPage page, PageWindow request)
    {
        var response = new ListOffersResponse
        {
            Offers = { page.Items.Select(Offer.From) }
        };
        if (page.HasMore)
            response.NextToken = PageRequest.NextToken(request.Offset + request.Limit);

        return response;
    }
}
