using Billing.Api.Configuration;
using Billing.Api.Tests.Support;
using Microsoft.Extensions.Options;

namespace Billing.Api.Tests.Configuration;

public sealed class ProductsOptionsTests
{
    private const string Client = "elwark.folio.api";
    private const string Origin = "https://folio.example.test";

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

    private static ProductRegistration Product(string client, string origin) =>
        new() { Id = "folio", ClientId = client, ReturnOrigins = [origin] };

    private static ProductsOptions Options(params ProductRegistration[] products) =>
        new() { Products = [.. products] };

    private static ValidateOptionsResult Validate(string environment, ProductsOptions options) =>
        new ProductsOptions.Validator(new TestEnvironment(environment)).Validate(null, options);
}
