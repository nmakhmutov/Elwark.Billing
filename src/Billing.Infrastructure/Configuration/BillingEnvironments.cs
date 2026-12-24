using Microsoft.Extensions.Hosting;

namespace Billing.Infrastructure.Configuration;

public static class BillingEnvironments
{
    private const string Ci = "Ci";

    extension(IHostEnvironment environment)
    {
        public bool RequiresDatabaseCertificate() =>
            !environment.IsDevelopment() && !environment.IsEnvironment(Ci);
    }
}
