using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Billing.Api.Configuration;
using Billing.Api.Grpc.Clients;
using Billing.Domain;
using Billing.Integration.Tests.Support;
using Billing.Tests.Shared;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;
using Microsoft.Extensions.Options;
using DomainEventId = Billing.Domain.EventId;
using WireEventId = Elwark.Contracts.Common.V1.EventId;

namespace Billing.Integration.Tests.Delivery;

public sealed class ProductTransportTests : IDisposable
{
    private const string SkipReason = "macOS cannot serve TLS 1.3.";
    private const string ServerName = "localhost";
    private const string Scope = "folio.billing-events.receive";
    private const string AnotherServerName = "other.example.test";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PingDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

    private readonly X509Certificate2 _root = X509Certificate2.CreateAuthority("billing-test-root");
    private readonly X509Certificate2 _otherRoot = X509Certificate2.CreateAuthority("stranger-root");

    public static bool PlatformServesTls13 => !OperatingSystem.IsMacOS();

    public void Dispose()
    {
        _root.Dispose();
        _otherRoot.Dispose();
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task HandleBillingEvent_TrustedPrivateRoot_Succeeds()
    {
        using var certificate = _root.IssueServerCertificate(ServerName);
        await using var product = await ProductServer.StartAsync(certificate);
        using var channels = Channels(product, _root);
        var request = Request();

        var response = await channels.For(new ProductId(TestProducts.Folio)).Client.HandleBillingEventAsync(
            request,
            cancellationToken: TestContext.Current.CancellationToken
        );

        Assert.Equal(request.Reversed.EventId, response.EventId);
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task HandleBillingEvent_AnotherRoot_FailsTheTlsHandshake()
    {
        using var certificate = _root.IssueServerCertificate(ServerName);
        await using var product = await ProductServer.StartAsync(certificate);
        using var channels = Channels(product, _otherRoot);
        var client = channels.For(new ProductId(TestProducts.Folio)).Client;

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            client.HandleBillingEventAsync(Request(), cancellationToken: TestContext.Current.CancellationToken)
                .ResponseAsync
        );

        var cause = Assert.IsType<HttpRequestException>(error.Status.DebugException);
        Assert.Equal(HttpRequestError.SecureConnectionError, cause.HttpRequestError);
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task HandleBillingEvent_CertificateForAnotherHost_FailsTheTlsHandshake()
    {
        using var certificate = _root.IssueServerCertificate(AnotherServerName);
        await using var product = await ProductServer.StartAsync(certificate);
        using var channels = Channels(product, _root);
        var client = channels.For(new ProductId(TestProducts.Folio)).Client;

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            client.HandleBillingEventAsync(Request(), cancellationToken: TestContext.Current.CancellationToken)
                .ResponseAsync
        );

        var cause = Assert.IsType<HttpRequestException>(error.Status.DebugException);
        Assert.Equal(HttpRequestError.SecureConnectionError, cause.HttpRequestError);
        Assert.Empty(product.Received);
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task HandleBillingEvent_ServerOffersOnlyTls12_FailsTheTlsHandshake()
    {
        using var certificate = _root.IssueServerCertificate(ServerName);
        await using var product = await ProductServer.StartAsync(certificate, SslProtocols.Tls12);
        using var channels = Channels(product, _root);
        var client = channels.For(new ProductId(TestProducts.Folio)).Client;

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            client.HandleBillingEventAsync(Request(), cancellationToken: TestContext.Current.CancellationToken)
                .ResponseAsync
        );

        var cause = Assert.IsType<HttpRequestException>(error.Status.DebugException);
        Assert.Equal(HttpRequestError.SecureConnectionError, cause.HttpRequestError);
        Assert.Empty(product.Received);
    }

    [Fact]
    public async Task HandleBillingEvent_CallerCancels_ThrowsOperationCanceled()
    {
        await using var product = await ProductServer.StartAsync();
        product.Answer = async (_, context) =>
        {
            await Task.Delay(Timeout.Infinite, context.CancellationToken);

            return new HandleBillingEventResponse();
        };
        using var channels = Plaintext(product.Address);
        var client = channels.For(new ProductId(TestProducts.Folio)).Client;
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var call = client.HandleBillingEventAsync(Request(), cancellationToken: caller.Token);
        await product.FirstReceived.WaitAsync(Patience, TestContext.Current.CancellationToken);

        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.ResponseAsync);
    }

    [Fact]
    public void CreateHandler_AnyProduct_PingsAndRecyclesConnectionsOverTls13Only()
    {
        using var handler = ProductEventChannels.CreateHandler();

        Assert.Equal(HttpKeepAlivePingPolicy.Always, handler.KeepAlivePingPolicy);
        Assert.Equal(PingDelay, handler.KeepAlivePingDelay);
        Assert.Equal(PingTimeout, handler.KeepAlivePingTimeout);
        Assert.Equal(ConnectionLifetime, handler.PooledConnectionLifetime);
        Assert.Equal(SslProtocols.Tls13, handler.SslOptions.EnabledSslProtocols);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
    }

    private static ProductEventChannels Plaintext(string address) =>
        Registered(new ProductRegistration
        {
            Id = TestProducts.Folio,
            EventsEndpoint = address,
            EventsScope = Scope
        });

    private static ProductEventChannels Registered(ProductRegistration registration) =>
        new(Options.Create(new ProductsOptions { Products = [registration] }));

    private static HandleBillingEventRequest Request() =>
        new() { Reversed = new PurchaseReversed { EventId = WireEventId.From(DomainEventId.New()) } };

    private static ProductEventChannels Channels(ProductServer product, X509Certificate2 trusted)
    {
        var registration = new ProductRegistration
        {
            Id = TestProducts.Folio,
            EventsEndpoint = $"https://{ServerName}:{new Uri(product.Address).Port}",
            EventsScope = Scope,
            EventsRootCertificatePem = trusted.ExportCertificatePem()
        };

        return Registered(registration);
    }
}
