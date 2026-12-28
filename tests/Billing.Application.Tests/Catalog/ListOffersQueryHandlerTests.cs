using Billing.Application.Catalog;
using Billing.Application.Catalog.ListOffers;
using Billing.Application.Tests.Support;
using Billing.Domain;

namespace Billing.Application.Tests.Catalog;

public sealed class ListOffersQueryHandlerTests
{
    private static readonly Currency Euro = new("EUR");
    private readonly Reader _reader = new(
    [
        Entry("first"),
        Entry("second")
    ]);

    [Fact]
    public async Task Handle_ForeignProduct_ReturnsForbidden()
    {
        var query = Query(new ProductId("fit"), limit: 1);

        var result = await new ListOffersQueryHandler(_reader).Handle(query, TestContext.Current.CancellationToken);

        Assert.IsType<Failure.ForeignProduct>(result.Failure());
    }

    private static ListOffersQuery Query(ProductId product, int limit, Country? country = null) =>
        new(CheckoutScenario.Caller, product, country, new PageWindow(0, limit));

    private static ListedOffer Entry(string sku) =>
        new(
            new SkuId(sku),
            CheckoutScenario.Caller.ProductId,
            new Money(CheckoutScenario.BasePrice, Euro),
            SkuAttributes.None
        );

    private sealed class Reader(IReadOnlyList<ListedOffer> entries) : IOfferReader
    {
        public Task<IReadOnlyList<ListedOffer>> ListAsync(
            ProductId productId,
            Country? country,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult<IReadOnlyList<ListedOffer>>(
                entries
                    .Skip(offset)
                    .Take(count)
                    .ToArray()
            );
    }
}
