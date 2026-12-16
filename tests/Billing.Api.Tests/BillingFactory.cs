using Billing.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Billing.Api.Tests;

internal sealed class BillingFactory(
    string connectionString = BillingFactory.UnavailableDatabase,
    string environment = "Production",
    bool fake = false,
    string authority = BillingFactory.Issuer
) : WebApplicationFactory<Program>
{
    internal const string Issuer = "https://identity.example.test/";
    internal const string UnavailableDatabase = "Host=127.0.0.1;Port=1;Database=billing;Timeout=1;Pooling=false";

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseEnvironment(environment)
            .UseSetting(BillingConfiguration.ConnectionStringKey, connectionString)
            .UseSetting("Billing:Identity:Authority", authority)
            .UseSetting("Billing:Providers:Fake:Enabled", fake.ToString());
}
