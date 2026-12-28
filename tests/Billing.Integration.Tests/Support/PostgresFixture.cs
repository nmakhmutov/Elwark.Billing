using Billing.Application;
using Billing.Application.Delivery;
using Billing.Infrastructure;
using Billing.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Billing.Integration.Tests.Support;

public sealed class PostgresFixture : IAsyncLifetime
{
    private const string DdlRole = "billing_ddl";
    private const string RuntimeRole = "billing_runtime";
    private readonly string _ddlPassword = Guid.NewGuid().ToString("N");
    private readonly string _runtimePassword = Guid.NewGuid().ToString("N");
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("billing")
        .Build();
    private IHost _host = null!;

    public string ConnectionString => ConnectionFor(RuntimeRole);

    internal Task<CliProcess> MigrateAsync(string environment = "Ci", string? role = RuntimeRole) =>
        CliProcess.RunAsync("migrate", ConnectionFor(DdlRole), role, environment);

    internal Task<CliProcess> VerifyAsync() =>
        CliProcess.RunAsync("verify-database", ConnectionString);

    private string ConnectionFor(string role) =>
        new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString())
        {
            Username = role,
            Password = role == RuntimeRole ? _runtimePassword : _ddlPassword
        }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await _postgres.StartAsync(cancellationToken);
        await ArrangeAsync($"""
            CREATE ROLE {DdlRole} LOGIN PASSWORD '{_ddlPassword}';
            CREATE ROLE {RuntimeRole} LOGIN PASSWORD '{_runtimePassword}';
            ALTER DATABASE billing OWNER TO {DdlRole};
            """);
        var migrated = await MigrateAsync();
        Assert.True(migrated.ExitCode == 0, migrated.Error);
        var verified = await VerifyAsync();
        Assert.True(verified.ExitCode == 0, verified.Error);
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
    }

    public async ValueTask DisposeAsync()
    {
        _host?.Dispose();
        await _postgres.DisposeAsync();
    }

    internal AsyncServiceScope CreateScope() =>
        _host.Services.CreateAsyncScope();

    internal Task ResetAsync() =>
        ArrangeAsync("""
            TRUNCATE offers, offer_prices, providers, provider_items, checkouts, orders,
                manual_refund_attempts, provider_events, outbox, account_deletion_receipts, account_deletion_jobs,
                fake_refunds, refund_check_limits
            RESTART IDENTITY
            """);

    internal async Task ArrangeAsync(string sql)
    {
        await using var admin = new NpgsqlConnection(_postgres.GetConnectionString());
        await admin.OpenAsync(CancellationToken.None);
        await using var command = new NpgsqlCommand(sql, admin);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
