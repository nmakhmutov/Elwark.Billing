using Billing.Application;
using Billing.Application.Catalog.ListOffers;
using Elwark.Contracts.Common.V1;
using DomainCountry = Billing.Domain.Country;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class ListOffersRequest
{
    internal ListOffersQuery ToQuery(ProductClient caller) =>
        new(caller, Common.V1.ProductId.ToDomain(ProductId), ToCountry(), PageRequest.ToDomain(Page));

    private DomainCountry? ToCountry()
    {
        if (!HasCountry)
            return null;

        return DomainCountry.TryParse(Country, out var country)
            ? country
            : throw "country".ToInvalidArgument();
    }
}
