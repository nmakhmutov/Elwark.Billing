using Billing.Application;
using Billing.Application.Catalog.SeedFakeCatalog;
using Billing.Domain;
using Billing.Domain.Offers;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class CatalogPersistenceTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string FolioProSku = "folio.pro.v1.seats-2";
    private const int FolioProPriceMinorUnits = 7900;

    [Theory]
    [InlineData(null)]
    [InlineData("DE")]
    public async Task SaveChanges_SecondActivePriceInTheDatabase_Throws(string? country)
    {
        await Postgres.SeedOfferAsync(CatalogSeeding.Sku, TestProducts.Folio);
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var sku = new SkuId(CatalogSeeding.Sku);
        var offer = await context.Set<Offer>().SingleAsync(x => x.Sku == sku, TestContext.Current.CancellationToken);
        offer.AddPrice(
            new PriceId(Guid.CreateVersion7()),
            new Money(1, new Currency("USD")),
            Country.TryParse(country, out var parsed) ? parsed : null,
            TestTime.Now
        );

        var save = () => context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<DbUpdateException>(save);
    }

    [Fact]
    public async Task MigrateDatabase_DevelopmentRunTwice_SeedsOneOffer()
    {
        await MigrateAsync();

        await MigrateAsync();

        var offer = Assert.Single(await ReadOffersAsync());
        Assert.Equal(new SkuId(FolioProSku), offer.Sku);
        Assert.Equal(new ProductId(TestProducts.Folio), offer.ProductId);
        Assert.Equal(
            [new SkuAttribute("major", "1"), new SkuAttribute("seats", "2")],
            offer.Attributes.Items
        );
        var price = Assert.Single(offer.Prices);
        Assert.Null(price.Country);
        Assert.Equal(new Money(FolioProPriceMinorUnits, new Currency("EUR")), price.Price);
        Assert.Equal(PaymentProvider.Fake, Assert.Single(price.ProviderItems).ProviderId);
    }

    [Fact]
    public async Task MigrateDatabase_ExistingOffer_IsNotOverwritten()
    {
        await Postgres.SeedOfferAsync(FolioProSku, TestProducts.Fit);

        await MigrateAsync();

        var offer = Assert.Single(await ReadOffersAsync());
        Assert.Equal(new ProductId(TestProducts.Fit), offer.ProductId);
        Assert.Equal(2, offer.Prices.Count);
    }

    [Fact]
    public async Task MigrateDatabase_LegacyOffer_PreservesItAndAddsTheCurrentOffer()
    {
        await Postgres.SeedOfferAsync(CatalogSeeding.Sku, TestProducts.Folio);

        await MigrateAsync();

        var offers = await ReadOffersAsync();
        Assert.Equal(2, offers.Count);
        var saved = Assert.Single(offers, offer => offer.Sku == new SkuId(CatalogSeeding.Sku));
        Assert.Equal(2, saved.Prices.Count);
        Assert.Contains(offers, offer => offer.Sku == new SkuId(FolioProSku));
    }

    [Fact]
    public async Task ChangePrice_SameAmount_KeepsTheRowVersion()
    {
        await Postgres.SeedOfferAsync(CatalogSeeding.Sku, TestProducts.Folio);
        var version = Assert.Single(await ReadOffersAsync()).Version;

        await Postgres.ChangeOfferAsync(
            CatalogSeeding.Sku,
            offer => offer.ChangePrice(
                offer.PriceFor(null)!.Id,
                new Money(CatalogSeeding.BasePrice, new Currency("EUR")),
                TestTime.Now.AddMinutes(1)
            )
        );

        Assert.Equal(version, Assert.Single(await ReadOffersAsync()).Version);
    }

    [Fact]
    public async Task SeedFakeCatalog_ParallelRuns_BothSucceed()
    {
        await using var blocker = await BlockingTransaction.StartAsync(
            Postgres,
            (context, token) => context.Database.LockAdvisoryAsync(
                AdvisoryLockKey.ForProvider(PaymentProvider.Fake),
                token
            )
        );
        var first = SeedAsync();
        var second = SeedAsync();
        await Postgres.WaitUntilBlockedAsync(2);
        await blocker.CommitAsync();

        var results = await Task.WhenAll(first, second);

        Assert.Equal([false, false], results.Select(result => result.IsFailure));
        Assert.Single(await ReadOffersAsync());
    }

    private async Task<Result<Unit>> SeedAsync()
    {
        await using var scope = Postgres.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var result = await sender.Send(new SeedFakeCatalogCommand(), TestContext.Current.CancellationToken);

        return result;
    }

    private async Task MigrateAsync()
    {
        var run = await Postgres.MigrateAsync(Environments.Development);
        Assert.True(run.ExitCode == 0, run.Error);
    }

    private async Task<IReadOnlyList<Offer>> ReadOffersAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var offers = await context.Set<Offer>()
            .AsNoTracking()
            .Include(offer => offer.Prices)
            .ThenInclude(price => price.ProviderItems)
            .ToListAsync(TestContext.Current.CancellationToken);

        return offers;
    }
}
