using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Billing.Tests.Shared;

internal sealed class TestCertificate
{
    private const string Subject = "CN=billing-test-root";

    private static readonly DateTimeOffset NotBefore = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NotAfter = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public string Pem { get; } = CreatePem();

    private static string CreatePem()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var request = new CertificateRequest(Subject, key, HashAlgorithmName.SHA384);
        using var certificate = request.CreateSelfSigned(NotBefore, NotAfter);

        return certificate.ExportCertificatePem();
    }
}
