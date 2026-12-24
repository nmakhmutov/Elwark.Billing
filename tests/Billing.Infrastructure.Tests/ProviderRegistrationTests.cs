using Billing.Application.Providers;
using Billing.Domain.PaymentProviders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Billing.Infrastructure.Tests;

public sealed class ProviderRegistrationTests
{
    [Fact]
    public async Task AddBillingInfrastructure_ProductionHost_RegistersNoFakeProvider()
    {
        await using var services = Services(Environments.Production, fake: false);

        var providers = services.GetServices<IPaymentProvider>();

        Assert.DoesNotContain(providers, provider => provider.Id == PaymentProvider.Fake);
    }

    [Fact]
    public async Task AddBillingInfrastructure_FakeEnabledInDevelopment_RegistersTheFakeProvider()
    {
        await using var services = Services(Environments.Development, fake: true);

        var providers = services.GetServices<IPaymentProvider>();

        Assert.Contains(providers, provider => provider.Id == PaymentProvider.Fake);
    }

    private static ServiceProvider Services(string environment, bool fake)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Billing:Providers:Fake:Enabled"] = fake.ToString()
        });
        builder.AddBillingInfrastructure();

        return builder.Services.BuildServiceProvider();
    }
}
