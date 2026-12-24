using System.Collections.Frozen;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Billing.Api.Configuration;
using Billing.Domain;
using Billing.Domain.Extensions;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Net.Client;
using Microsoft.Extensions.Options;

namespace Billing.Api.Grpc.Clients;

internal sealed class ProductEventChannels : IDisposable
{
    private const int MaximumReceiveMessageSize = 64 * 1024;

    private static readonly TimeSpan PingDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromMinutes(5);

    private readonly List<GrpcChannel> _channels = [];
    private readonly List<X509Certificate2> _roots = [];
    private readonly FrozenDictionary<ProductId, ProductDestination> _destinations;

    public ProductEventChannels(IOptions<ProductsOptions> options) =>
        _destinations = options.Value.Products
            .Where(product => product.EventsEndpoint.IsNotEmpty)
            .ToFrozenDictionary(product => new ProductId(product.Id), Open);

    public IReadOnlyCollection<ProductId> Products =>
        _destinations.Keys;

    public ProductDestination For(ProductId product) =>
        _destinations[product];

    public void Dispose()
    {
        foreach (var channel in _channels)
            channel.Dispose();

        foreach (var root in _roots)
            root.Dispose();
    }

    internal static SocketsHttpHandler CreateHandler() =>
        new()
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            KeepAlivePingDelay = PingDelay,
            KeepAlivePingTimeout = PingTimeout,
            KeepAlivePingPolicy = HttpKeepAlivePingPolicy.Always,
            PooledConnectionLifetime = ConnectionLifetime,
            SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = SslProtocols.Tls13 }
        };

    private ProductDestination Open(ProductRegistration product)
    {
        var handler = CreateHandler();
        var roots = product.LoadEventsRoots();
        if (roots.IsNotEmpty)
        {
            var policy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                RevocationMode = X509RevocationMode.NoCheck
            };
            policy.CustomTrustStore.AddRange(roots);
            handler.SslOptions.CertificateChainPolicy = policy;
            _roots.AddRange(roots);
        }

        var channel = GrpcChannel.ForAddress(
            product.EventsEndpoint,
            new GrpcChannelOptions
            {
                HttpHandler = handler,
                DisposeHttpClient = true,
                ThrowOperationCanceledOnCancellation = true,
                MaxReceiveMessageSize = MaximumReceiveMessageSize
            }
        );
        _channels.Add(channel);

        return new ProductDestination(
            new BillingEventsService.BillingEventsServiceClient(channel),
            product.EventsScope
        );
    }
}
