using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Support;

internal static class ReceiptSeeding
{
    internal const long Price = 1_299;
    internal const string Currency = "USD";

    extension(PostgresFixture postgres)
    {
        internal Task SeedPurchaseAsync(Guid id, long account, DateTimeOffset purchasedAt, string product = "fit") =>
            postgres.SeedOrderAsync(id, account, order => order.Pay(purchasedAt), product);

        internal async Task SeedPurchasesAsync(long account, int count, DateTimeOffset purchasedAt)
        {
            foreach (var index in Enumerable.Range(0, count))
                await postgres.SeedPurchaseAsync(Guid.CreateVersion7(), account, purchasedAt.AddSeconds(index));
        }

        internal async Task SeedOrderAsync(Guid id, long account, Action<Order> change, string product = "fit")
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var now = TestTime.Now;
            var request = new CheckoutRequest(
                new ProductId(product),
                new AccountId(account),
                new IdempotencyKey($"receipt-{id:N}"),
                new SkuId($"{product}.sku"),
                null,
                new ReturnUrl("https://example.test/return")
            );
            var quote = new CheckoutQuote(
                new PriceId(Guid.CreateVersion7()),
                new Money(Price, new Currency(Currency)),
                SkuAttributes.None,
                new ProviderId("fake"),
                new ProviderItem("item")
            );
            var checkout = Checkout.Reserve(
                new CheckoutId(Guid.CreateVersion7()),
                request,
                quote,
                now.AddHours(1),
                now
            );
            var order = Order.Open(new OrderId(id), checkout, new ProviderOrderId($"order-{id:N}"), now);
            change(order);
            context.Add(checkout);
            context.Add(order);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }
}
