using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Billing.Tests.Shared;

internal sealed class TestCertificate
{
    private const string Subject = "CN=billing-test-root";

    public string Pem { get; } = CreatePem();

    private static string CreatePem()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var request = new CertificateRequest(Subject, key, HashAlgorithmName.SHA384);
        var notBefore = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(notBefore, notBefore.AddYears(1));

        return certificate.ExportCertificatePem();
    }
}
