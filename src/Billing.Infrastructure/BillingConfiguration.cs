using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Billing.Infrastructure;

public static class BillingConfiguration
{
    extension(IHostApplicationBuilder builder)
    {
        public string GetBillingConnection()
        {
            var flag = builder.Configuration["Billing:Providers:Fake:Enabled"] ?? bool.FalseString;
            if (!bool.TryParse(flag, out var fakeEnabled))
                throw new InvalidOperationException("Billing:Providers:Fake:Enabled must be a boolean.");

            if (fakeEnabled && !builder.Environment.IsDevelopment() && !builder.Environment.IsStaging())
                throw new InvalidOperationException("FakeProvider is only allowed in Development and Staging.");

            var connection = builder.Configuration.GetConnectionString("Billing");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:Billing is required.");

            return connection;
        }
    }
}
