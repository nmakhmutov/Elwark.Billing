using Mediator;

namespace Billing.Application.Catalog.ListManagedOffers;

public sealed record ListManagedOffersQuery(PageWindow Page) : IQuery<Result<PagedList<OfferDetails>>>;

internal sealed class ListManagedOffersQueryHandler(ICatalogAdministrationReader catalog)
    : IQueryHandler<ListManagedOffersQuery, Result<PagedList<OfferDetails>>>
{
    public async ValueTask<Result<PagedList<OfferDetails>>> Handle(
        ListManagedOffersQuery query,
        CancellationToken cancellationToken
    )
    {
        var offers = await catalog.ListOffersAsync(query.Page.Offset, query.Page.Limit + 1, cancellationToken);

        return new Success<PagedList<OfferDetails>>(PagedList<OfferDetails>.From(offers, query.Page.Limit));
    }
}
