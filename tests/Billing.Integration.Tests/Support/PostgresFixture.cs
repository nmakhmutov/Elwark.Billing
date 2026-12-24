using Billing.Application;
using Billing.Application.Delivery;
using Billing.Infrastructure;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Billing.Integration.Tests.Support;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private IHost _host = null!;

    public string ConnectionString => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await _postgres.StartAsync(cancellationToken);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PostgresConnectionSettings.ConnectionStringKey] = ConnectionString
        });
        builder.Services.AddBillingApplication();
        builder.AddBillingInfrastructure();
        builder.Services.AddSingleton<IBillingEventSender, UnusedEventSender>();
        _host = builder.Build();
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _host.Dispose();
        await _postgres.DisposeAsync();
    }

    internal AsyncServiceScope CreateScope() =>
        _host.Services.CreateAsyncScope();

    internal async Task ResetAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Database.ExecuteSqlRawAsync(
            """
            TRUNCATE offers, offer_prices, providers, provider_items, checkouts, orders, provider_events, outbox
            RESTART IDENTITY
            """,
            TestContext.Current.CancellationToken
        );
    }
}
