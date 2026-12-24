using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Billing.Worker.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Worker;

internal sealed class MaintenanceOptions
{
    public const string SectionPath = "Maintenance";

    public Uri? Endpoint { get; init; }

    public string? RootCertificatePem { get; init; }

    public X509Certificate2Collection LoadRoots()
    {
        var roots = new X509Certificate2Collection();
        if (RootCertificatePem.IsNotEmpty)
            roots.ImportFromPem(RootCertificatePem);

        return roots;
    }

    internal sealed class Validator(bool requiresTls) : IValidateOptions<MaintenanceOptions>
    {
        public ValidateOptionsResult Validate(string? name, MaintenanceOptions options)
        {
            var failures = new List<string>();
            if (options.Endpoint is not { IsAbsoluteUri: true, Scheme: "http" or "https", UserInfo: "" })
                failures.Add($"{SectionPath}:{nameof(Endpoint)} must be an HTTP(S) URI.");
            else if (requiresTls && options.Endpoint.Scheme != Uri.UriSchemeHttps)
                failures.Add($"{SectionPath}:{nameof(Endpoint)} must be an HTTPS URI outside Development.");

            if (options.RootCertificatePem.IsNotEmpty && !HasCertificates(options))
                failures.Add($"{SectionPath}:{nameof(RootCertificatePem)} must hold PEM certificates.");

            return failures.IsEmpty
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(failures);
        }

        private static bool HasCertificates(MaintenanceOptions options)
        {
            try
            {
                var roots = options.LoadRoots();
                var found = roots.IsNotEmpty;
                foreach (var root in roots)
                    root.Dispose();

                return found;
            }
            catch (CryptographicException)
            {
                return false;
            }
        }
    }
}
