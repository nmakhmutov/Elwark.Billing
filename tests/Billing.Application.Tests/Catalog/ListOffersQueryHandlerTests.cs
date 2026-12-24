using Billing.Application.Catalog;
using Billing.Application.Catalog.ListOffers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Offers;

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
    public async Task Handle_MoreThanALimit_ReturnsOnePageWithMore()
    {
        var query = Query(CheckoutScenario.Product, limit: 1);

        var result = await new ListOffersQueryHandler(_reader).Handle(query, TestContext.Current.CancellationToken);

        Assert.Equal(new SkuId("first"), Assert.Single(result.Value().Items).Sku);
        Assert.True(result.Value().HasMore);
    }

    [Fact]
    public async Task Handle_CountryWithOwnPrice_ReturnsThatPrice()
    {
        var query = Query(CheckoutScenario.Product, limit: 2, country: new Country("DE"));

        var result = await new ListOffersQueryHandler(_reader).Handle(query, TestContext.Current.CancellationToken);

        Assert.All(result.Value().Items, item => Assert.Equal(CheckoutScenario.CountryPrice, item.Price.MinorUnits));
        Assert.False(result.Value().HasMore);
    }

    [Fact]
    public async Task Handle_ForeignProduct_ReturnsForbidden()
    {
        var query = Query(new ProductId("fit"), limit: 1);

        var result = await new ListOffersQueryHandler(_reader).Handle(query, TestContext.Current.CancellationToken);

        Assert.IsType<Failure.ForeignProduct>(result.Failure());
    }

    private static ListOffersQuery Query(ProductId product, int limit, Country? country = null) =>
        new(CheckoutScenario.Caller, product, country, new PageWindow(0, limit));

    private static CatalogEntry Entry(string sku) =>
        new(
            new SkuId(sku),
            SkuAttributes.None,
            [
                new ListedPrice(new PriceId(Guid.CreateVersion7()), new Money(CheckoutScenario.BasePrice, Euro), null),
                new ListedPrice(
                    new PriceId(Guid.CreateVersion7()),
                    new Money(CheckoutScenario.CountryPrice, Euro),
                    new Country("DE")
                )
            ]
        );

    private sealed class Reader(IReadOnlyList<CatalogEntry> entries) : IOfferReader
    {
        public Task<IReadOnlyList<CatalogEntry>> ListAsync(
            ProductId productId,
            Country? country,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult<IReadOnlyList<CatalogEntry>>(
                entries
                    .Skip(offset)
                    .Take(count)
                    .ToArray()
            );
    }
}
