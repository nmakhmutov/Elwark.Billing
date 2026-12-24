using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Support;

internal static class CheckoutSeeding
{
    internal const string Url = "https://pay.example.test/session";
    internal static readonly TimeSpan Expired = TimeSpan.FromHours(-1);
    internal static readonly TimeSpan Live = TimeSpan.FromHours(1);

    extension(PostgresFixture postgres)
    {
        internal async Task SeedCheckoutsAsync(string prefix, int count, TimeSpan expiresIn)
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            foreach (var index in Enumerable.Range(0, count))
                context.AddCheckout($"{prefix}-{index}", Url, expiresIn);

            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        internal async Task<List<CheckoutRow>> CheckoutsAsync()
        {
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

            var checkouts = await context.Set<CheckoutRow>()
                .AsNoTracking()
                .OrderBy(checkout => checkout.IdempotencyKey)
                .ToListAsync(TestContext.Current.CancellationToken);

            return checkouts;
        }
    }
}
