using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;

namespace Billing.Integration.Tests.Support;

internal static class RowSeeding
{
    extension(BillingDbContext context)
    {
        internal Offer AddOffer(SkuId sku)
        {
            var now = TestTime.Now;
            var offer = Offer.Create(sku, new ProductId("fit"), SkuAttributes.None, now);
            context.Add(offer);

            return offer;
        }

        internal Checkout AddCheckout(
            string idempotencyKey,
            string product = "fit",
            string? url = null,
            DateTimeOffset? expiresAt = null
        )
        {
            var now = TestTime.Now;
            var request = new CheckoutRequest(
                new ProductId(product),
                new AccountId(42),
                new IdempotencyKey(idempotencyKey),
                new SkuId("sku"),
                null,
                new ReturnUrl("https://example.test/return")
            );
            var quote = new CheckoutQuote(
                new PriceId(Guid.CreateVersion7()),
                new Money(100, new Currency("EUR")),
                SkuAttributes.None,
                new ProviderId("fake"),
                new ProviderItem("item")
            );
            var checkout = Checkout.Reserve(
                new CheckoutId(Guid.CreateVersion7()),
                request,
                quote,
                expiresAt ?? now.AddHours(1),
                now
            );
            if (url is not null)
                checkout.Host(new HostedUrl(url), now);

            context.Add(checkout);

            return checkout;
        }
    }
}
