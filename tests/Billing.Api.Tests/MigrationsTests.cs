using System.Data;
using Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Api.Tests;

public sealed class MigrationsTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Migrations_EmptyDatabase_CreatesAllTables()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var provider = new ServiceCollection()
            .AddBillingInfrastructure(postgres.ConnectionString)
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        await db.Database.MigrateAsync(ct);

        Assert.Single(await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.OpenConnectionAsync(ct);
        var connection = db.Database.GetDbConnection();
        using var tables = await connection.GetSchemaAsync("Tables", ct);
        var names = tables.AsEnumerable()
            .Where(row => row.Field<string>("table_schema") == "public")
            .Select(row => row.Field<string>("table_name")!)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Subset(names, new HashSet<string>(StringComparer.Ordinal)
        {
            "offers", "offer_prices", "providers", "provider_items", "checkouts", "orders", "provider_events", "outbox",
            "qrtz_job_details", "qrtz_triggers", "qrtz_simple_triggers", "qrtz_simprop_triggers", "qrtz_cron_triggers",
            "qrtz_blob_triggers", "qrtz_calendars", "qrtz_paused_trigger_grps", "qrtz_paused_job_grps",
            "qrtz_fired_triggers", "qrtz_scheduler_state", "qrtz_locks", "qrtz_execution_history",
            "qrtz_misfire_history", "qrtz_job_status", "qrtz_trigger_status"
        });
    }
}
