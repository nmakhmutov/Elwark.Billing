using Billing.Domain;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Common.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AdminListOffersRequest = Elwark.Contracts.Billing.Admin.V1.ListOffersRequest;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class CatalogReadOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private const string OtherSku = "fit.pro.v1";
    private const string Reference = "vault://providers/fake";

    private static readonly Guid First = new("00000000-0000-7000-8000-000000000001");
    private static readonly Guid Last = new("ffffffff-ffff-7000-8000-000000000001");
    private static readonly Money Euros = new(100, new Currency("EUR"));

    [Fact]
    public async Task ListOffers_SeveralOffers_ReturnsThemOrderedBySku()
    {
        await Postgres.SeedOfferAsync(OtherSku, TestProducts.Fit);

        var response = await Operations.ListOffersAsync(new AdminListOffersRequest(), Viewer);

        Assert.Equal([OtherSku, Sku], response.Offers.Select(offer => offer.Sku.Value));
        Assert.Equal(TestProducts.Fit, response.Offers[0].ProductId.Value);
        Assert.True(response.Offers[0].Active);
        Assert.Equal(TestTime.Now.AddMicroseconds(2), response.Offers[0].UpdatedAt.ToDateTimeOffset());
        Assert.Equal("seats", Assert.Single(response.Offers[0].Attributes).Key);
    }

    [Fact]
    public async Task ListOffers_NextPage_ReturnsFollowingOffers()
    {
        await Postgres.SeedOfferAsync(OtherSku, TestProducts.Fit);
        var first = await Operations.ListOffersAsync(
            new AdminListOffersRequest { Page = new PageRequest { Limit = 1 } },
            Viewer
        );

        var response = await Operations.ListOffersAsync(
            new AdminListOffersRequest { Page = new PageRequest { Limit = 1, Token = first.NextToken } },
            Viewer
        );

        Assert.Equal(Sku, Assert.Single(response.Offers).Sku.Value);
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListPrices_NoFilter_ReturnsPricesOrderedBySkuAndId()
    {
        await Postgres.SeedOfferAsync(OtherSku, TestProducts.Fit);
        await SeedPriceAsync(Last, "FR");
        await SeedPriceAsync(First, "IT");

        var response = await Operations.ListPricesAsync(new ListPricesRequest(), Viewer);

        Assert.Equal([OtherSku, OtherSku, Sku, Sku, Sku, Sku], response.Prices.Select(price => price.Sku.Value));
        Assert.Equal(WirePrice(First), response.Prices[2].PriceId);
        Assert.Equal(WirePrice(Last), response.Prices[^1].PriceId);
    }

    [Fact]
    public async Task ListPrices_SkuFilter_ReturnsPricesOfThatSkuWithBindings()
    {
        await Postgres.SeedOfferAsync(OtherSku, TestProducts.Fit);

        var response = await Operations.ListPricesAsync(new ListPricesRequest { Sku = WireSku() }, Viewer);

        var country = Assert.Single(response.Prices, price => price.HasCountry);
        Assert.Equal(2, response.Prices.Count);
        Assert.All(response.Prices, price => Assert.Equal(Sku, price.Sku.Value));
        Assert.Equal(CatalogSeeding.PricedCountry, country.Country);
        Assert.Equal(CatalogSeeding.CountryPrice, country.AmountMinor);
        Assert.Equal("EUR", country.Currency);
        Assert.True(country.Active);
        var binding = Assert.Single(country.Bindings);
        Assert.Equal(Fake, binding.ProviderId.Value);
        Assert.Equal(Item + "-c", binding.ProviderItem);
        Assert.True(binding.Active);
    }

    [Fact]
    public async Task ListPrices_ProviderAndItemOfOneBinding_ReturnsThatPrice()
    {
        var request = new ListPricesRequest { ProviderId = WireProvider(), ProviderItem = Item };

        var response = await Operations.ListPricesAsync(request, Viewer);

        Assert.False(Assert.Single(response.Prices).HasCountry);
    }

    [Fact]
    public async Task ListPrices_ProviderAndItemOfDifferentBindings_ReturnsNothing()
    {
        await Postgres.SeedProviderAsync(new Billing.Domain.ProviderId("stripe"), 1);
        var request = new ListPricesRequest { ProviderId = WireProvider("stripe"), ProviderItem = Item };

        var response = await Operations.ListPricesAsync(request, Viewer);

        Assert.Empty(response.Prices);
    }

    [Fact]
    public async Task ListPrices_InactiveFilter_ReturnsOnlyInactivePrices()
    {
        await Postgres.ChangeOfferAsync(Sku, offer => offer.DeactivatePrice(
            offer.Prices.Single(price => price.Country is null).Id,
            TestTime.Now
        ));

        var response = await Operations.ListPricesAsync(new ListPricesRequest { Active = false }, Viewer);

        Assert.False(Assert.Single(response.Prices).Active);
    }

    [Fact]
    public async Task ListProviders_SeveralProviders_ReturnsThemOrderedById()
    {
        await Postgres.SeedProviderAsync(new Billing.Domain.ProviderId("alpha"), 3);

        var response = await Operations.ListProvidersAsync(new ListProvidersRequest(), Viewer);

        Assert.Equal(["alpha", Fake], response.Providers.Select(provider => provider.ProviderId.Value));
        Assert.True(response.Providers[0].Enabled);
        Assert.Equal(3, response.Providers[0].Priority);
        Assert.Equal(["EUR"], response.Providers[0].Currencies);
    }

    [Fact]
    public async Task ListProviders_ProviderWithSecretReference_NeverReturnsIt()
    {
        await SetSecretReferenceAsync();

        var response = await Operations.ListProvidersAsync(new ListProvidersRequest(), Admin);

        Assert.DoesNotContain(Reference, response.ToString());
    }

    private Task SeedPriceAsync(Guid id, string country) =>
        Postgres.ChangeOfferAsync(
            Sku,
            offer => offer.AddPrice(new Billing.Domain.PriceId(id), Euros, new Country(country), TestTime.Now)
        );

    private async Task SetSecretReferenceAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Set<PaymentProvider>()
            .ExecuteUpdateAsync(
                set => set.SetProperty(provider => provider.SecretReference, Reference),
                TestContext.Current.CancellationToken
            );
    }
}
