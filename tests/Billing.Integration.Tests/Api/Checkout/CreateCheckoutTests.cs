using Billing.Domain.PaymentProviders;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.Checkout;

public sealed class CreateCheckoutTests(PostgresFixture postgres) : CheckoutTest(postgres)
{
    private const long ChangedPrice = 9900;
    private const string UnpricedCountry = "FR";

    [Fact]
    public async Task CreateCheckout_SameIdempotencyKey_ReturnsSameSession()
    {
        var first = await CreateAsync();

        var repeated = await CreateAsync();

        Assert.Equal(first, repeated);
    }

    [Fact]
    public async Task CreateCheckout_AfterFifteenMinuteWindow_CreatesNewSession()
    {
        var first = await CreateAsync();
        Clock.Advance(Domain.Checkouts.Checkout.Window);

        var next = await CreateAsync();

        Assert.NotEqual(first.CheckoutId, next.CheckoutId);
        Assert.NotEqual(first.Url, next.Url);
        var checkouts = await Postgres.ReadCheckoutsAsync();
        Assert.Single(checkouts, checkout => checkout.SupersededAt is null);
        Assert.Equal(2, checkouts.Count);
    }

    [Fact]
    public async Task CreateCheckout_UnknownSku_ReturnsNotFound()
    {
        var request = CheckoutRequest(sku: "unknown");

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_ForeignSku_ReturnsNotFound()
    {
        await Postgres.SeedOfferAsync("fit.plus", TestProducts.Fit, PaymentProvider.Fake);
        var request = CheckoutRequest(sku: "fit.plus");

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_InactiveOffer_ReturnsFailedPrecondition()
    {
        await Postgres.ChangeOfferAsync(CatalogSeeding.Sku, offer => offer.Deactivate(Clock.GetUtcNow()));

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync());

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_PriceChangedAfterCreation_KeepsQuotedPrice()
    {
        var first = await CreateAsync();
        await Postgres.ChangeOfferAsync(
            CatalogSeeding.Sku,
            offer => offer.ChangePrice(
                offer.PriceFor(null)!.Id,
                new Domain.Money(ChangedPrice, new Domain.Currency("EUR")),
                Clock.GetUtcNow()
            )
        );

        var repeated = await CreateAsync();

        Assert.Equal(first, repeated);
        var checkout = Assert.Single(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(CatalogSeeding.BasePrice, checkout.Price.MinorUnits);
    }

    [Fact]
    public async Task CreateCheckout_ProviderDisabled_ReturnsUnavailable()
    {
        await Postgres.DisableProviderAsync(PaymentProvider.Fake);

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync());

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.Empty(await Postgres.ReadCheckoutsAsync());
    }

    [Fact]
    public async Task CreateCheckout_SameKeyOtherSku_ReturnsAlreadyExists()
    {
        await Postgres.SeedOfferAsync("folio.pro.v1.seats-5", TestProducts.Folio, PaymentProvider.Fake);
        await CreateAsync();
        var request = CheckoutRequest(sku: "folio.pro.v1.seats-5");

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.AlreadyExists, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_ReturnUrlOnOtherOrigin_ReturnsInvalidArgument()
    {
        var request = CheckoutRequest(returnUrl: "https://folio.example.test.attacker.test/done");

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_FirstProviderRejects_FallsBackToTheNext()
    {
        await Postgres.SeedProviderAsync(RejectingProvider.Name, 1);
        await Postgres.SeedOfferAsync("folio.team", TestProducts.Folio, RejectingProvider.Name, PaymentProvider.Fake);

        var session = await CreateAsync(CheckoutRequest(sku: "folio.team"));

        var checkouts = await Postgres.ReadCheckoutsAsync();
        Assert.Equal(
            [RejectingProvider.Name, PaymentProvider.Fake],
            checkouts.Select(checkout => checkout.ProviderId)
        );
        Assert.Equal(checkouts[0].ExpiresAt, checkouts[1].ExpiresAt);
        Assert.EndsWith(checkouts[1].Id.ToString()!, session.Url);
    }

    [Theory]
    [InlineData(CatalogSeeding.PricedCountry, CatalogSeeding.CountryPrice)]
    [InlineData(UnpricedCountry, CatalogSeeding.BasePrice)]
    public async Task CreateCheckout_Country_QuotesThePriceListOffersShows(string country, long price)
    {
        var offers = OffersRequest();
        offers.Country = country;
        var listed = await Host.ListOffersAsync(TestTokens.Product(), offers);

        await CreateAsync(CheckoutRequest(country: country));

        var checkout = Assert.Single(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(price, checkout.Price.MinorUnits);
        Assert.Equal(price, Assert.Single(listed.Offers).AmountMinor);
        Assert.Equal(new Domain.Country(country), checkout.Country);
    }

    [Fact]
    public async Task CreateCheckout_SameKeyOtherCountry_ReturnsAlreadyExists()
    {
        await CreateAsync(CheckoutRequest(country: CatalogSeeding.PricedCountry));
        var request = CheckoutRequest(country: UnpricedCountry);

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.AlreadyExists, error.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("de")]
    [InlineData("DEU")]
    [InlineData("D\0")]
    public async Task CreateCheckout_InvalidCountry_ReturnsItsFieldViolation(string country)
    {
        var request = CheckoutRequest(country: country);

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("country", Assert.Single(detail.Violations).Field);
        Assert.Empty(await Postgres.ReadCheckoutsAsync());
    }

    [Fact]
    public async Task GetCheckout_PendingSession_ReturnsUrl()
    {
        var session = await CreateAsync();

        var response = await ReadAsync(session.CheckoutId);

        Assert.Equal(CheckoutStatus.Pending, response.Status);
        Assert.Equal(session.Url, response.Url);
    }

    [Fact]
    public async Task GetCheckout_ExpiredSession_ReturnsExpiredWithoutUrl()
    {
        var session = await CreateAsync();
        Clock.Advance(Domain.Checkouts.Checkout.Window);

        var response = await ReadAsync(session.CheckoutId);

        Assert.Equal(CheckoutStatus.Expired, response.Status);
        Assert.False(response.HasUrl);
    }

    [Fact]
    public async Task GetCheckout_OtherAccount_ReturnsNotFound()
    {
        var session = await CreateAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => ReadAsync(session.CheckoutId, account: Account + 1));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task GetCheckout_OtherProduct_ReturnsNotFound()
    {
        var session = await CreateAsync();

        var error = await Assert.ThrowsAsync<RpcException>(
            () => ReadAsync(session.CheckoutId, client: TestProducts.FitClient)
        );

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_ReceiptsClient_ReturnsPermissionDenied()
    {
        var token = TestTokens.Machine();

        var error = await Assert.ThrowsAsync<RpcException>(
            () => Host.CreateCheckoutAsync(token, CheckoutRequest())
        );

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_CompletedKeyAfterTheWindow_ReturnsFailedPrecondition()
    {
        await CreateAsync();
        await Postgres.CompleteCheckoutsAsync();
        Clock.Advance(Domain.Checkouts.Checkout.Window);

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync());

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Single(await Postgres.ReadCheckoutsAsync());
    }

    [Theory]
    [InlineData("folio\0", Key, ReturnUrl, "sku", "invalid")]
    [InlineData("folio\n", Key, ReturnUrl, "sku", "invalid")]
    [InlineData(CatalogSeeding.Sku, "a\0", ReturnUrl, "idempotency_key", "invalid")]
    [InlineData(CatalogSeeding.Sku, Key, "https://folio.example.test/\0", "return_url", "invalid")]
    [InlineData(CatalogSeeding.Sku, Key, "https://пример.test/", "return_url", "punycode_required")]
    public async Task CreateCheckout_InvalidWireValue_ReturnsItsFieldViolation(
        string sku,
        string key,
        string returnUrl,
        string field,
        string rule
    )
    {
        var request = CheckoutRequest(sku, key, returnUrl);

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync(request));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        var violation = Assert.Single(detail.Violations);
        Assert.Equal((field, rule), (violation.Field, violation.Rule));
    }
}
