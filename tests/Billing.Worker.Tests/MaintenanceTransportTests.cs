using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Billing.Tests.Shared;
using Billing.Worker.Security;
using Billing.Worker.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Grpc.Net.Client;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Billing.Worker.Tests;

public sealed class MaintenanceTransportTests
{
    private static readonly TimeSpan PingDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

    [Theory]
    [InlineData(MachineTokenProvider.HttpClientName)]
    [InlineData(nameof(BillingMaintenanceService.BillingMaintenanceServiceClient))]
    public async Task CreateHandler_RegisteredClient_UsesTls13WithoutRedirectsOrValidationBypass(string client)
    {
        await using var services = new WorkerServices().Build();

        var handler = PrimaryHandler(services, client);

        Assert.False(handler.AllowAutoRedirect);
        Assert.Equal(SslProtocols.Tls13, handler.SslOptions.EnabledSslProtocols);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
    }

    [Fact]
    public async Task CreateHandler_AnyConnection_PingsAndRecyclesIt()
    {
        await using var services = new WorkerServices().Build();

        using var handler = services.GetRequiredService<MaintenanceTransport>().CreateHandler();

        Assert.Equal(HttpKeepAlivePingPolicy.Always, handler.KeepAlivePingPolicy);
        Assert.Equal(PingDelay, handler.KeepAlivePingDelay);
        Assert.Equal(PingTimeout, handler.KeepAlivePingTimeout);
        Assert.Equal(ConnectionLifetime, handler.PooledConnectionLifetime);
    }

    [Fact]
    public async Task ConfigureChannel_MaintenanceClient_ThrowsOperationCanceledOnCancellation()
    {
        await using var services = new WorkerServices().Build();
        var factory = services.GetRequiredService<IOptionsMonitor<GrpcClientFactoryOptions>>()
            .Get(nameof(BillingMaintenanceService.BillingMaintenanceServiceClient));
        var channel = new GrpcChannelOptions();

        foreach (var configure in factory.ChannelOptionsActions)
            configure(channel);

        Assert.True(channel.ThrowOperationCanceledOnCancellation);
    }

    [Fact]
    public async Task CreateHandler_NoRootCertificate_KeepsSystemTrust()
    {
        await using var services = new WorkerServices().Build();
        var transport = services.GetRequiredService<MaintenanceTransport>();

        using var handler = transport.CreateHandler();

        Assert.Null(handler.SslOptions.CertificateChainPolicy);
    }

    [Fact]
    public async Task CreateHandler_RootCertificate_TrustsCertificatesOfThatAuthority()
    {
        using var authority = X509Certificate2.CreateAuthority("billing-test-root");
        using var server = authority.IssueServerCertificate();

        var trusted = await IsTrustedAsync(authority, server);

        Assert.True(trusted);
    }

    [Fact]
    public async Task CreateHandler_RootCertificate_RejectsCertificatesOfAnotherAuthority()
    {
        using var authority = X509Certificate2.CreateAuthority("billing-test-root");
        using var stranger = X509Certificate2.CreateAuthority("stranger-root");
        using var server = stranger.IssueServerCertificate();

        var trusted = await IsTrustedAsync(authority, server);

        Assert.False(trusted);
    }

    private static async Task<bool> IsTrustedAsync(X509Certificate2 root, X509Certificate2 server)
    {
        await using var services = new WorkerServices()
            .With(WorkerServices.RootCertificateKey, root.ExportCertificatePem())
            .Build();
        using var handler = services.GetRequiredService<MaintenanceTransport>().CreateHandler();
        SslClientAuthenticationOptions ssl = handler.SslOptions;
        using var chain = new X509Chain { ChainPolicy = ssl.CertificateChainPolicy! };

        return chain.Build(server);
    }

    private static SocketsHttpHandler PrimaryHandler(IServiceProvider services, string client)
    {
        var handler = services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(client);

        return Innermost(handler);
    }

    private static SocketsHttpHandler Innermost(HttpMessageHandler handler) =>
        handler is DelegatingHandler delegating
            ? Innermost(delegating.InnerHandler!)
            : (SocketsHttpHandler)handler;
}
