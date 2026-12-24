using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Billing.Infrastructure.Configuration;

internal static class FakeProviderConfiguration
{
    private const string EnabledKey = "Billing:Providers:Fake:Enabled";

    extension(IHostApplicationBuilder builder)
    {
        public bool ValidateFakeProvider()
        {
            var flag = builder.Configuration[EnabledKey] ?? bool.FalseString;
            if (!bool.TryParse(flag, out var enabled))
                throw new InvalidOperationException($"{EnabledKey} must be a boolean.");

            if (enabled && !builder.Environment.IsDevelopment() && !builder.Environment.IsStaging())
                throw new InvalidOperationException("FakeProvider is only allowed in Development and Staging.");

            return enabled;
        }
    }
}
