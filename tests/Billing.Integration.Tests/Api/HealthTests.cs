using System.Net;
using Billing.Integration.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Billing.Integration.Tests.Api;

public sealed class HealthTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Health_ApplicationPoolExhausted_UsesIndependentConnection()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(Postgres.ConnectionString)
        {
            MaxPoolSize = 1,
            MinPoolSize = 0
        }.ConnectionString;
        await using var factory = new BillingFactory(connectionString, "Development", trustRoot: false);
        using var client = factory.CreateClient();
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        await using var held = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);

        using var response = await client.GetAsync("/readyz", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
