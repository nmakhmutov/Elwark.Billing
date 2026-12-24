using Mediator;

namespace Billing.Application.Catalog.ListPrices;

public sealed record ListPricesQuery(PriceFilter Filter, PageWindow Page) : IQuery<Result<PagedList<PriceDetails>>>;

internal sealed class ListPricesQueryHandler(ICatalogAdministrationReader catalog)
    : IQueryHandler<ListPricesQuery, Result<PagedList<PriceDetails>>>
{
    public async ValueTask<Result<PagedList<PriceDetails>>> Handle(
        ListPricesQuery query,
        CancellationToken cancellationToken
    )
    {
        var prices = await catalog.ListPricesAsync(
            query.Filter,
            query.Page.Offset,
            query.Page.Limit + 1,
            cancellationToken
        );

        return new Success<PagedList<PriceDetails>>(PagedList<PriceDetails>.From(prices, query.Page.Limit));
    }
}
