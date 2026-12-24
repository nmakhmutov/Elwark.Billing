using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;

namespace Billing.Integration.Tests.Support;

internal static class RowSeeding
{
    extension(BillingDbContext context)
    {
        internal OfferRow AddOffer(SkuId sku)
        {
            var now = TimeProvider.System.UtcNow;
            var offer = context.Add(new OfferRow());
            offer.Property(x => x.Sku).CurrentValue = sku;
            offer.Property(x => x.ProductId).CurrentValue = new ProductId("fit");
            offer.Property(x => x.UpdatedAt).CurrentValue = now;

            return offer.Entity;
        }

        internal CheckoutRow AddCheckout(string idempotencyKey, string? url = null, TimeSpan? expiresIn = null)
        {
            var now = TimeProvider.System.UtcNow;
            var checkout = context.Add(new CheckoutRow());
            checkout.Property(x => x.Id).CurrentValue = new CheckoutId(Guid.CreateVersion7());
            checkout.Property(x => x.AccountId).CurrentValue = new AccountId(42);
            checkout.Property(x => x.ProductId).CurrentValue = new ProductId("fit");
            checkout.Property(x => x.IdempotencyKey).CurrentValue = idempotencyKey;
            checkout.Property(x => x.Sku).CurrentValue = new SkuId("sku");
            checkout.Property(x => x.PriceId).CurrentValue = new PriceId(Guid.CreateVersion7());
            checkout.Property(x => x.Currency).CurrentValue = "EUR";
            checkout.Property(x => x.ProviderId).CurrentValue = new ProviderId("fake");
            checkout.Property(x => x.ProviderItem).CurrentValue = "item";
            checkout.Property(x => x.ReturnUrl).CurrentValue = "https://example.test/return";
            checkout.Property(x => x.CreatedAt).CurrentValue = now;
            checkout.Property(x => x.ExpiresAt).CurrentValue = now.Add(expiresIn ?? TimeSpan.FromHours(1));
            checkout.Property(x => x.Url).CurrentValue = url;
            checkout.Property(x => x.UpdatedAt).CurrentValue = now;

            return checkout.Entity;
        }
    }
}
