using Billing.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Quartz;

namespace Billing.Worker.Tests;

public sealed class StartupTests
{
    [Fact]
    public async Task Build_Development_ResolvesSchedulerFactory()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Billing:Providers:Fake:Enabled"] = "true",
            [BillingConfiguration.ConnectionStringKey] = "Host=127.0.0.1;Database=billing"
        });
        builder.AddBillingWorker();

        await using var application = builder.Build();

        Assert.NotNull(application.Services.GetRequiredService<ISchedulerFactory>());
    }

    [Fact]
    public void Startup_FakeProviderEnabledInProduction_Throws()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var production = factory.WithWebHostBuilder(builder => builder
            .UseEnvironment(Environments.Production)
            .UseSetting("Billing:Providers:Fake:Enabled", "true")
        );

        var error = Assert.Throws<InvalidOperationException>(() => production.CreateClient());

        Assert.Contains("FakeProvider", error.Message);
    }
}
