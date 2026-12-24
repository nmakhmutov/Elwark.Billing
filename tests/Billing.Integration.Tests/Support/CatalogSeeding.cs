using Billing.Domain;
using Billing.Domain.Offers;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Support;

internal static class CatalogSeeding
{
    public const string Sku = "folio.pro.v1.seats-1";
    public const long BasePrice = 4900;
    public const long CountryPrice = 3900;
    public const string PricedCountry = "DE";

    private static readonly Currency Euro = new("EUR");

    extension(PostgresFixture postgres)
    {
        internal async Task SeedProviderAsync(ProviderId id, int priority)
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            context.Add(PaymentProvider.Register(id, priority, [Euro], TestTime.Now));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        internal async Task SeedOfferAsync(string sku, string product, params ProviderId[] routes)
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var now = TestTime.Now;
            var attributes = new SkuAttributes([new SkuAttribute("seats", "1")]);
            var offer = Offer.Create(new SkuId(sku), new ProductId(product), attributes, now);
            var basePrice = new PriceId(Guid.CreateVersion7());
            var countryPrice = new PriceId(Guid.CreateVersion7());
            offer.AddPrice(basePrice, new Money(BasePrice, Euro), null, now);
            offer.AddPrice(countryPrice, new Money(CountryPrice, Euro), new Country(PricedCountry), now);
            foreach (var (index, provider) in routes.Index())
            {
                offer.AddProviderItem(basePrice, provider, new ProviderItem($"{sku}-{provider}"), index, now);
                offer.AddProviderItem(countryPrice, provider, new ProviderItem($"{sku}-{provider}-c"), index, now);
            }

            context.Add(offer);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        internal async Task ChangeOfferAsync(string sku, Action<Offer> change)
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var id = new SkuId(sku);
            var offer = await context.Set<Offer>()
                .Include(x => x.Prices)
                .SingleAsync(x => x.Sku == id, TestContext.Current.CancellationToken);
            change(offer);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        internal async Task DisableProviderAsync(ProviderId id)
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var provider = await context.Set<PaymentProvider>()
                .SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken);
            provider.Disable(TestTime.Now);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        internal async Task CompleteCheckoutsAsync()
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await context.Set<Domain.Checkouts.Checkout>()
                .ExecuteUpdateAsync(
                    set => set.SetProperty(x => x.Status, Domain.Checkouts.CheckoutStatus.Completed),
                    TestContext.Current.CancellationToken
                );
        }

        internal async Task<IReadOnlyList<Domain.Checkouts.Checkout>> ReadCheckoutsAsync()
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var checkouts = await context.Set<Domain.Checkouts.Checkout>()
                .AsNoTracking()
                .OrderBy(x => x.CreatedAt)
                .ToListAsync(TestContext.Current.CancellationToken);

            return checkouts;
        }
    }
}
