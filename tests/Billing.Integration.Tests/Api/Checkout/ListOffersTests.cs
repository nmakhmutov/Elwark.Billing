using Billing.Domain.PaymentProviders;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Common.V1;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.Checkout;

public sealed class ListOffersTests(PostgresFixture postgres) : CheckoutTest(postgres)
{
    private const string SecondSku = "folio.pro.v1.seats-5";

    [Fact]
    public async Task ListOffers_CountryWithOwnPrice_ReturnsCountryPrice()
    {
        var request = OffersRequest();
        request.Country = CatalogSeeding.PricedCountry;

        var response = await Host.ListOffersAsync(TestTokens.Product(), request);

        Assert.Equal(CatalogSeeding.CountryPrice, Assert.Single(response.Offers).AmountMinor);
    }

    [Fact]
    public async Task ListOffers_CountryWithoutOwnPrice_ReturnsBasePrice()
    {
        var request = OffersRequest();
        request.Country = "FR";

        var response = await Host.ListOffersAsync(TestTokens.Product(), request);

        Assert.Equal(CatalogSeeding.BasePrice, Assert.Single(response.Offers).AmountMinor);
    }

    [Fact]
    public async Task ListOffers_ProductFilter_ReturnsOnlyThatProduct()
    {
        await Postgres.SeedOfferAsync("fit.plus", TestProducts.Fit, PaymentProvider.Fake);

        var response = await Host.ListOffersAsync(TestTokens.Product(), OffersRequest());

        var offer = Assert.Single(response.Offers);
        Assert.Equal(CatalogSeeding.Sku, offer.Sku.Value);
        Assert.Equal("seats", Assert.Single(offer.Attributes).Key);
    }

    [Fact]
    public async Task ListOffers_NextToken_ReturnsFollowingItems()
    {
        await Postgres.SeedOfferAsync(SecondSku, TestProducts.Folio, PaymentProvider.Fake);
        var request = OffersRequest();
        request.Page = new PageRequest { Limit = 1 };
        var first = await Host.ListOffersAsync(TestTokens.Product(), request);
        request.Page.Token = first.NextToken;

        var second = await Host.ListOffersAsync(TestTokens.Product(), request);

        Assert.Equal(SecondSku, Assert.Single(second.Offers).Sku.Value);
        Assert.False(second.HasNextToken);
    }

    [Fact]
    public async Task ListOffers_MalformedToken_ReturnsInvalidArgument()
    {
        var request = OffersRequest();
        request.Page = new PageRequest { Token = "!" };

        var error = await Assert.ThrowsAsync<RpcException>(
            () => Host.ListOffersAsync(TestTokens.Product(), request)
        );

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Theory]
    [InlineData("folio\0", null, "product_id")]
    [InlineData("folio\t", null, "product_id")]
    [InlineData(TestProducts.Folio, "D\0", "country")]
    public async Task ListOffers_InvalidWireValue_ReturnsItsFieldViolation(
        string product,
        string? country,
        string field
    )
    {
        var request = OffersRequest(product);
        request.Country = country ?? CatalogSeeding.PricedCountry;

        var error = await Assert.ThrowsAsync<RpcException>(
            () => Host.ListOffersAsync(TestTokens.Product(), request)
        );

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal(field, Assert.Single(detail.Violations).Field);
    }

    [Fact]
    public async Task ListOffers_ForeignProduct_ReturnsPermissionDenied()
    {
        var request = OffersRequest(TestProducts.Fit);

        var error = await Assert.ThrowsAsync<RpcException>(
            () => Host.ListOffersAsync(TestTokens.Product(), request)
        );

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }
}
