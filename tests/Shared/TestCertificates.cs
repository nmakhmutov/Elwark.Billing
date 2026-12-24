using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Billing.Tests.Shared;

internal static class TestCertificates
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
    private const string HostName = "billing-api";

    extension(X509Certificate2)
    {
        internal static X509Certificate2 CreateAuthority(string name)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA384);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            var now = TimeProvider.System.GetUtcNow();

            return request.CreateSelfSigned(now.AddDays(-2), now.AddDays(30));
        }
    }

    extension(X509Certificate2 authority)
    {
        internal X509Certificate2 IssueServerCertificate(string hostName = HostName)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            var request = new CertificateRequest($"CN={hostName}", key, HashAlgorithmName.SHA384);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(hostName);
            request.CertificateExtensions.Add(names.Build());
            request.CertificateExtensions.Add(
                new X509EnhancedKeyUsageExtension([new Oid(ServerAuthentication)], false)
            );
            var now = TimeProvider.System.GetUtcNow();

            using var certificate = request.Create(authority, now.AddDays(-1), now.AddDays(10), [1, 2, 3, 4]);

            return certificate.CopyWithPrivateKey(key);
        }
    }
}
