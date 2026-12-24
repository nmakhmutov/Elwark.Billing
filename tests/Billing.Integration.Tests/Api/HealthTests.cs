using System.Net;
using Billing.Integration.Tests.Support;

namespace Billing.Integration.Tests.Api;

public sealed class HealthTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Health_DatabaseAvailable_ReturnsHealthy()
    {
        await using var factory = new BillingFactory(Postgres.ConnectionString, "Development", trustRoot: false);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/readyz", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
