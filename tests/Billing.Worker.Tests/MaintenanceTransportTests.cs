using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Billing.Tests.Shared;
using Billing.Worker.Security;
using Billing.Worker.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Worker.Tests;

public sealed class MaintenanceTransportTests
{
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
