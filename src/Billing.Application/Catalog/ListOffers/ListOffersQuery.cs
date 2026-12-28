using Billing.Domain;
using Mediator;

namespace Billing.Application.Catalog.ListOffers;

public sealed record ListOffersQuery(ProductClient Caller, ProductId ProductId, Country? Country, PageWindow Page)
    : IQuery<Result<OfferPage>>;

internal sealed class ListOffersQueryHandler(IOfferReader offers) : IQueryHandler<ListOffersQuery, Result<OfferPage>>
{
    public async ValueTask<Result<OfferPage>> Handle(ListOffersQuery query, CancellationToken cancellationToken)
    {
        if (query.ProductId != query.Caller.ProductId)
            return new Failure.ForeignProduct();

        var entries = await offers.ListAsync(
            query.ProductId,
            query.Country,
            query.Page.Offset,
            query.Page.Limit + 1,
            cancellationToken
        );
        var items = entries
            .Take(query.Page.Limit)
            .ToArray();

        return new Success<OfferPage>(new OfferPage(items, entries.Count > query.Page.Limit));
    }
}
