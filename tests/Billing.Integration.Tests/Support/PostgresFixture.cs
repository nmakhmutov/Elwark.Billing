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

    internal async Task AssertRecoveryOwnersAsync(Guid deleted, Guid control, long account)
    {
        var settings = new NpgsqlConnectionStringBuilder(ConnectionString) { Pooling = false };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        var ct = TestContext.Current.CancellationToken;
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT count(*) FILTER (WHERE id = @deleted AND account_id IS NULL),
                   count(*) FILTER (WHERE id = @control AND account_id = @account)
            FROM orders
            """, connection);
        command.Parameters.AddWithValue("deleted", deleted);
        command.Parameters.AddWithValue("control", control);
        command.Parameters.AddWithValue("account", account);
        await using var rows = await command.ExecuteReaderAsync(ct);
        Assert.True(await rows.ReadAsync(ct));
        Assert.Equal(1, rows.GetInt64(0));
        Assert.Equal(1, rows.GetInt64(1));
    }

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

    internal async Task<string> BackupAsync()
    {
        var path = $"/tmp/billing-recovery-{Guid.NewGuid():N}.dump";
        var args = new List<string>
        {
            "pg_dump", "--username", "postgres", "--dbname", "billing", "--data-only", "--format=custom",
            "--file", path, "--table", "outbox_sequence_seq"
        };
        foreach (var table in RecoveryTables)
        {
            args.Add("--table");
            args.Add(table);
        }
        var result = await _postgres.ExecAsync(args, TestContext.Current.CancellationToken);
        if (result.ExitCode != 0)
        {
            await RemoveBackupAsync(path);
            Assert.Fail("pg_dump failed.");
        }

        return path;
    }

    internal async Task RestoreAsync(string path)
    {
        await ArrangeAsync($"TRUNCATE {string.Join(", ", RecoveryTables)} RESTART IDENTITY");
        var result = await _postgres.ExecAsync(
            ["pg_restore", "--username", "postgres", "--dbname", "billing", "--data-only", "--exit-on-error", path],
            TestContext.Current.CancellationToken
        );
        Assert.True(result.ExitCode == 0, "Recovery process failed.");
    }

    internal async Task RemoveBackupAsync(string path)
    {
        var result = await _postgres.ExecAsync(["rm", "-f", path], CancellationToken.None);
        Assert.True(result.ExitCode == 0, "Recovery process failed.");
    }

    private static readonly string[] RecoveryTables =
    [
        "offers", "offer_prices", "providers", "provider_items", "checkouts", "orders",
        "manual_refund_attempts", "provider_events", "outbox", "account_deletion_receipts", "account_deletion_jobs",
        "refund_check_limits"
    ];

    internal async Task ArrangeAsync(string sql)
    {
        await using var admin = new NpgsqlConnection(_postgres.GetConnectionString());
        await admin.OpenAsync(CancellationToken.None);
        await using var command = new NpgsqlCommand(sql, admin);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
