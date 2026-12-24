extern alias worker;

using System.Net;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Billing.Tests.Shared;
using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using worker::Billing.Worker;
using Client =
    worker::Elwark.Contracts.Billing.Maintenance.V1.BillingMaintenanceService.BillingMaintenanceServiceClient;

namespace Billing.Integration.Tests.Worker;

public sealed class MaintenanceTlsTests : IDisposable
{
    private const string SkipReason = "macOS cannot serve TLS 1.3.";
    private const string ServerName = "localhost";
    private const string OtherName = "billing-api";
    private const string TokenClientName = "BillingMaintenanceMachineTokens";
    private const long ClearedCount = 1;

    private readonly X509Certificate2 _root = X509Certificate2.CreateAuthority("billing-test-root");
    private readonly X509Certificate2 _otherRoot = X509Certificate2.CreateAuthority("stranger-root");

    public static bool PlatformServesTls13 => !OperatingSystem.IsMacOS();

    public void Dispose()
    {
        _root.Dispose();
        _otherRoot.Dispose();
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task ClearExpiredCheckoutUrls_TrustedRootAndHostName_Succeeds()
    {
        using var certificate = _root.IssueServerCertificate(ServerName);
        await using var api = await StartApiAsync(certificate);
        using var host = BuildWorker(api, _root);
        var client = host.Services.GetRequiredService<Client>();

        var response = await client.ClearExpiredCheckoutUrlsAsync(
            new Empty(),
            cancellationToken: TestContext.Current.CancellationToken
        );

        Assert.Equal(ClearedCount, response.ClearedCount);
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task ClearExpiredCheckoutUrls_AnotherRoot_FailsTheTlsHandshake()
    {
        using var certificate = _root.IssueServerCertificate(ServerName);
        await using var api = await StartApiAsync(certificate);
        using var host = BuildWorker(api, _otherRoot);
        var client = host.Services.GetRequiredService<Client>();

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            client.ClearExpiredCheckoutUrlsAsync(
                    new Empty(),
                    cancellationToken: TestContext.Current.CancellationToken
                )
                .ResponseAsync
        );

        Assert.Equal(StatusCode.Internal, error.StatusCode);
        var cause = Assert.IsType<HttpRequestException>(error.Status.DebugException);
        Assert.Equal(HttpRequestError.SecureConnectionError, cause.HttpRequestError);
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(PlatformServesTls13))]
    public async Task ClearExpiredCheckoutUrls_CertificateForAnotherHostName_FailsTheTlsHandshake()
    {
        using var certificate = _root.IssueServerCertificate(OtherName);
        await using var api = await StartApiAsync(certificate);
        using var host = BuildWorker(api, _root);
        var client = host.Services.GetRequiredService<Client>();

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            client.ClearExpiredCheckoutUrlsAsync(
                    new Empty(),
                    cancellationToken: TestContext.Current.CancellationToken
                )
                .ResponseAsync
        );

        Assert.Equal(StatusCode.Internal, error.StatusCode);
        var cause = Assert.IsType<HttpRequestException>(error.Status.DebugException);
        Assert.Equal(HttpRequestError.SecureConnectionError, cause.HttpRequestError);
    }

    private static async Task<WebApplication> StartApiAsync(X509Certificate2 certificate)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddGrpc();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
        {
            listen.Protocols = HttpProtocols.Http2;
            listen.UseHttps(certificate, https => https.SslProtocols = SslProtocols.Tls13);
        }));
        var app = builder.Build();
        app.MapGrpcService<ClearingService>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        return app;
    }

    private static IHost BuildWorker(WebApplication api, X509Certificate2 trusted)
    {
        var port = new Uri(api.Urls.Single()).Port;
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Production,
            DisableDefaults = true
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Maintenance:Endpoint"] = $"https://{ServerName}:{port}",
            ["Maintenance:RootCertificatePem"] = trusted.ExportCertificatePem(),
            ["MachineTokens:Endpoint"] = "https://identity.example.test/connect/token",
            ["MachineTokens:ClientSecret"] = "test-client-secret"
        });
        builder.AddBillingWorker();
        builder.Services.AddHttpClient(TokenClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new TokenEndpoint());

        return builder.Build();
    }

    private sealed class ClearingService : BillingMaintenanceService.BillingMaintenanceServiceBase
    {
        public override Task<ClearExpiredCheckoutUrlsResponse> ClearExpiredCheckoutUrls(
            Empty request,
            ServerCallContext context
        ) =>
            Task.FromResult(new ClearExpiredCheckoutUrlsResponse { ClearedCount = ClearedCount });
    }

    private sealed class TokenEndpoint : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new { access_token = "header.payload.signature", token_type = "Bearer", expires_in = 300 }
                )
            });
    }
}
