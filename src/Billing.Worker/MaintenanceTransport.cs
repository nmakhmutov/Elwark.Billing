using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Billing.Worker.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Worker;

internal sealed class MaintenanceTransport(IOptions<MaintenanceOptions> options) : IDisposable
{
    private readonly X509Certificate2Collection _roots = options.Value.LoadRoots();

    public SocketsHttpHandler CreateHandler()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = SslProtocols.Tls13 }
        };
        if (_roots.IsEmpty)
            return handler;

        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            RevocationMode = X509RevocationMode.NoCheck
        };
        policy.CustomTrustStore.AddRange(_roots);
        handler.SslOptions.CertificateChainPolicy = policy;

        return handler;
    }

    public void Dispose()
    {
        foreach (var root in _roots)
            root.Dispose();
    }
}
