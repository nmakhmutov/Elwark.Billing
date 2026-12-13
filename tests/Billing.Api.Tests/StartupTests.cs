using System.Net;

namespace Billing.Api.Tests;

public sealed class StartupTests
{
    [Fact]
    public void Startup_FakeProviderEnabledInProduction_Throws()
    {
        using var factory = new BillingFactory(fake: true);

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("FakeProvider", error.Message);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    public async Task Startup_FakeProviderEnabledInDevelopment_Starts(string environment)
    {
        await using var factory = new BillingFactory(environment: environment, fake: true);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void Startup_InsecureIdentityAuthority_Throws()
    {
        using var factory = new BillingFactory(authority: "http://identity.example.test/");

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("Billing:Identity:Authority", error.Message);
    }

    [Fact]
    public async Task Routing_UnmappedPath_ReturnsNotFound()
    {
        await using var factory = new BillingFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/fake-checkout/unknown", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Health_DatabaseUnavailable_ReturnsUnhealthy()
    {
        await using var factory = new BillingFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
