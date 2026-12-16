using Billing.Api.Tests;
using Billing.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Billing.Worker.Tests;

public sealed class WorkerTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Start_TwoWorkers_RegistersBothInPostgres()
    {
        const int replicas = 2;
        var cancellation = TestContext.Current.CancellationToken;
        var options = new DbContextOptionsBuilder<BillingDbContext>()
            .UseNpgsql(database.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var context = new BillingDbContext(options);
        await context.Database.MigrateAsync(cancellation);
        await using var first = new WorkerFactory(database.ConnectionString);
        await using var second = new WorkerFactory(database.ConnectionString);
        using var firstClient = first.CreateClient();
        using var secondClient = second.CreateClient();

        var count = await context.Database
            .SqlQueryRaw<int>("""SELECT count(*)::int AS "Value" FROM qrtz_scheduler_state""")
            .SingleAsync(cancellation);

        Assert.Equal(replicas, count);
    }

    private sealed class WorkerFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseSetting(BillingConfiguration.ConnectionStringKey, connectionString);
    }
}
