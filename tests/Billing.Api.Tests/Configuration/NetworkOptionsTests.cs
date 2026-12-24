using Billing.Api.Configuration;
using Billing.Api.Tests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Billing.Api.Tests.Configuration;

public sealed class NetworkOptionsTests
{
    private const string PublicUrl = "Kestrel:Endpoints:Health:Url";
    private const string GrpcUrl = "Kestrel:Endpoints:Grpc:Url";
    private const string GrpcProtocols = "Kestrel:Endpoints:Grpc:Protocols";
    private const string GrpcSslProtocol = "Kestrel:Endpoints:Grpc:SslProtocols:0";

    [Fact]
    public void Validate_ProductionEndpoints_Succeeds()
    {
        var validator = Validator(Environments.Production, ProductionEndpoints());

        var result = validator.Validate(null, ProductionOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_DevelopmentWithoutEndpoints_Succeeds()
    {
        var validator = Validator(Environments.Development, []);

        var result = validator.Validate(null, new NetworkOptions());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(PublicUrl, "http://*:9000")]
    [InlineData(GrpcUrl, "https://*:9001")]
    [InlineData(GrpcUrl, "http://*:8081")]
    [InlineData(GrpcUrl, "not-an-address")]
    [InlineData(GrpcProtocols, "Http1AndHttp2")]
    [InlineData(GrpcSslProtocol, "Tls12")]
    [InlineData("Kestrel:Endpoints:Grpc:SslProtocols:1", "Tls12")]
    [InlineData("Kestrel:Endpoints:Extra:Url", "http://*:9002")]
    public void Validate_ContradictingEndpoint_Fails(string key, string value)
    {
        var endpoints = ProductionEndpoints();
        endpoints[key] = value;
        var validator = Validator(Environments.Production, endpoints);

        var result = validator.Validate(null, ProductionOptions());

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_ProductionWithoutEndpoints_Fails()
    {
        var validator = Validator(Environments.Production, []);

        var result = validator.Validate(null, ProductionOptions());

        Assert.Contains("Kestrel:Endpoints", result.FailureMessage);
    }

    [Theory]
    [InlineData("", "billing-api")]
    [InlineData("billing.example.test:443", "billing-api")]
    [InlineData("billing.example.test", "")]
    [InlineData("billing.example.test", "*")]
    public void Validate_InvalidProductionHosts_Fails(string publicHost, string grpcHosts)
    {
        var validator = Validator(Environments.Production, ProductionEndpoints());

        var result = validator.Validate(
            null,
            new NetworkOptions { PublicHost = publicHost, GrpcAllowedHosts = grpcHosts }
        );

        Assert.True(result.Failed);
    }

    [Theory]
    [InlineData(0, 8081)]
    [InlineData(8080, 70000)]
    [InlineData(8080, 8080)]
    public void Validate_InvalidPorts_Fails(int publicPort, int grpcPort)
    {
        var validator = Validator(Environments.Development, []);

        var result = validator.Validate(null, new NetworkOptions { PublicPort = publicPort, GrpcPort = grpcPort });

        Assert.True(result.Failed);
    }

    private static NetworkOptions ProductionOptions() =>
        new() { PublicHost = "billing.example.test", GrpcAllowedHosts = "billing-api,billing-api.billing.svc" };

    private static Dictionary<string, string?> ProductionEndpoints() =>
        new()
        {
            [PublicUrl] = "http://*:8080",
            [GrpcUrl] = "https://*:8081",
            [GrpcProtocols] = "Http2",
            [GrpcSslProtocol] = "Tls13"
        };

    private static IValidateOptions<NetworkOptions> Validator(
        string environment,
        Dictionary<string, string?> settings
    ) =>
        new NetworkOptions.Validator(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            new TestEnvironment(environment)
        );
}
