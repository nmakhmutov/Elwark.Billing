using System.Net;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Microsoft.Extensions.Options;

namespace Billing.Integration.Tests.Api;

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

        using var response = await client.GetAsync("/healthz", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Startup_MissingRootCertificate_Throws(string environment)
    {
        await using var factory = new BillingFactory(environment: environment, trustRoot: false);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(
            () => factory.StartHostAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains(PostgresConnectionSettings.RootCertificateKey, error.Message);
    }

    [Fact]
    public async Task Startup_InsecureIdentityAuthority_Throws()
    {
        await using var factory = new BillingFactory(authority: "http://identity.example.test/");

        var error = await Assert.ThrowsAsync<OptionsValidationException>(
            () => factory.StartHostAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains("Billing:Identity:Authority", error.Message);
    }

    [Fact]
    public async Task Startup_PlaintextGrpcEndpointInProduction_Throws()
    {
        await using var factory = new BillingFactory(grpcUrl: "http://*:8081");

        var error = await Assert.ThrowsAsync<OptionsValidationException>(
            () => factory.StartHostAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains("HTTPS", error.Message);
    }

    [Theory]
    [InlineData("MachineTokens:ClientSecret")]
    [InlineData("MachineTokens:Endpoint")]
    public async Task Startup_EventsEndpointWithoutMachineCredentials_Throws(string setting)
    {
        await using var factory = new BillingFactory(overrides: ProductWithEvents("https://folio.example.test"));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(
            () => factory.StartHostAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains(setting, error.Message);
    }

    [Fact]
    public async Task Startup_PlaintextEventsEndpointInProduction_Throws()
    {
        await using var factory = new BillingFactory(overrides: ProductWithEvents("http://folio.example.test"));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(
            () => factory.StartHostAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains("Billing:Products:0:EventsEndpoint", error.Message);
    }

    [Fact]
    public async Task Routing_UnmappedPath_ReturnsNotFound()
    {
        await using var factory = new BillingFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/unmapped", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Render_FakeCheckoutPage_ProductionEnvironment_ReturnsNotFound()
    {
        await using var factory = new BillingFactory();
        using var client = factory.CreateClient();
        var path = $"/fake-checkout/{Guid.CreateVersion7()}";

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Render_FakeCheckoutPageInStagingWithoutTheFake_ReturnsNotFound()
    {
        await using var factory = new BillingFactory(environment: "Staging");
        using var client = factory.CreateClient();
        var path = $"/fake-checkout/{Guid.CreateVersion7()}";

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Render_FakeCheckoutPageInStagingWithTheFake_ReachesStorage()
    {
        await using var factory = new BillingFactory(environment: "Staging", fake: true);
        using var client = factory.CreateClient();
        var path = $"/fake-checkout/{Guid.CreateVersion7()}";

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Health_DatabaseUnavailable_ReturnsUnhealthy()
    {
        await using var factory = new BillingFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/readyz", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static Dictionary<string, string?> ProductWithEvents(string endpoint) =>
        new()
        {
            ["Billing:Products:0:Id"] = TestProducts.Folio,
            ["Billing:Products:0:ClientId"] = TestProducts.FolioClient,
            ["Billing:Products:0:ReturnOrigins:0"] = TestProducts.FolioOrigin,
            ["Billing:Products:0:EventsEndpoint"] = endpoint,
            ["Billing:Products:0:EventsScope"] = "folio.billing-events.receive"
        };
}
