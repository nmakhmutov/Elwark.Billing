using Billing.Domain;
using Billing.Domain.Offers;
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
        var items = new List<ListedOffer>();
        foreach (var entry in entries.Take(query.Page.Limit))
        {
            var price = new ActivePrices(entry.Prices).For(query.Country);
            if (price is not null)
                items.Add(new ListedOffer(entry.Sku, query.ProductId, price.Price, entry.Attributes));
        }

        return new Success<OfferPage>(new OfferPage(items, entries.Count > query.Page.Limit));
    }
}
