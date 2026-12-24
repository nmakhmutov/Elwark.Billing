using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class MigrationsTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Migrations_EmptyDatabase_CreatesAllTables()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var tables = await context.Database
            .SqlQuery<string>(
                $"""SELECT tablename::text AS "Value" FROM pg_tables WHERE schemaname = 'public'"""
            )
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "__EFMigrationsHistory",
                "checkouts",
                "offer_prices",
                "offers",
                "orders",
                "outbox",
                "provider_events",
                "provider_items",
                "providers"
            ],
            tables.Order(StringComparer.Ordinal)
        );
    }
}
