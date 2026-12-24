using Billing.Api.Configuration;
using Billing.Api.Tests.Support;
using Microsoft.Extensions.Options;

namespace Billing.Api.Tests.Configuration;

public sealed class ProductsOptionsTests
{
    private const string Client = "elwark.folio.api";
    private const string Origin = "https://folio.example.test";
    private const string Endpoint = "https://folio-events.example.test:8081";
    private const string Scope = "folio.billing-events.receive";
    private const string AnotherScope = "folio.billing-events.write";

    [Fact]
    public void Validate_ConfiguredProduct_Succeeds()
    {
        var options = Options(Product(Client, Origin));

        var result = Validate("Production", options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_DuplicateClient_Fails()
    {
        var options = Options(Product(Client, Origin), Product(Client, Origin));

        var result = Validate("Production", options);

        Assert.True(result.Failed);
    }

    [Theory]
    [InlineData("", Origin)]
    [InlineData("elwark.identity.api", Origin)]
    [InlineData("elwark.billing.worker", Origin)]
    [InlineData("elwark.billing.api", Origin)]
    [InlineData(Client, "")]
    [InlineData(Client, "http://folio.example.test")]
    [InlineData(Client, "http://localhost:3000")]
    [InlineData(Client, "https://folio.example.test/path")]
    [InlineData(Client, "https://пример.test")]
    public void Validate_InvalidProduct_Fails(string client, string origin)
    {
        var options = Options(Product(client, origin));

        var result = Validate("Production", options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_LoopbackHttpInDevelopment_Succeeds()
    {
        var options = Options(Product(Client, "http://localhost:3000"));

        var result = Validate("Development", options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_EventsEndpointWithScope_Succeeds()
    {
        var options = Options(Receiver(Client, Endpoint, Scope));

        var result = Validate("Production", options);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("http://folio-events.example.test", Scope, "")]
    [InlineData("folio-events.example.test", Scope, "")]
    [InlineData("https://user@folio-events.example.test", Scope, "")]
    [InlineData("https://folio-events.example.test/path", Scope, "")]
    [InlineData("https://folio-events.example.test/?query=1", Scope, "")]
    [InlineData(Endpoint, "", "")]
    [InlineData(Endpoint, "one two", "")]
    [InlineData(Endpoint, Scope, "not-a-certificate")]
    public void Validate_InvalidEventsSettings_Fails(string endpoint, string scope, string rootPem)
    {
        var product = Receiver(Client, endpoint, scope);
        product.EventsRootCertificatePem = rootPem;

        var result = Validate("Production", Options(product));

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_PlaintextEventsEndpointInDevelopment_Succeeds()
    {
        var options = Options(Receiver(Client, "http://localhost:9000", Scope));

        var result = Validate("Development", options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_TwoEndpointsForOneProduct_Fails()
    {
        var options = Options(
            Receiver(Client, Endpoint, Scope),
            Receiver("elwark.folio.web", Endpoint, AnotherScope)
        );

        var result = Validate("Production", options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_TwoProductsWithOneEventsScope_Fails()
    {
        var other = Receiver("elwark.fit.api", Endpoint, Scope);
        other.Id = "fit";

        var result = Validate("Production", Options(Receiver(Client, Endpoint, Scope), other));

        Assert.Contains($"{ProductsOptions.ProductsKey}:1:EventsScope", result.FailureMessage);
    }

    [Fact]
    public void Validate_TwoProductsWithDistinctEventsScopes_Succeeds()
    {
        var other = Receiver("elwark.fit.api", Endpoint, AnotherScope);
        other.Id = "fit";

        var result = Validate("Production", Options(Receiver(Client, Endpoint, Scope), other));

        Assert.True(result.Succeeded);
    }

    private static ProductRegistration Receiver(string client, string endpoint, string scope)
    {
        var product = Product(client, Origin);
        product.EventsEndpoint = endpoint;
        product.EventsScope = scope;

        return product;
    }

    private static ProductRegistration Product(string client, string origin) =>
        new() { Id = "folio", ClientId = client, ReturnOrigins = [origin] };

    private static ProductsOptions Options(params ProductRegistration[] products) =>
        new() { Products = [.. products] };

    private static ValidateOptionsResult Validate(string environment, ProductsOptions options) =>
        new ProductsOptions.Validator(new TestEnvironment(environment)).Validate(null, options);
}
