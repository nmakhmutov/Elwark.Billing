using Billing.Integration.Tests.Support;
using Npgsql;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class DatabaseCommandTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string History = """public."__EFMigrationsHistory" """;

    [Fact]
    public async Task VerifyDatabase_MissingHistory_FailsWithoutCreatingHistory()
    {
        await Postgres.ArrangeAsync($"ALTER TABLE {History} RENAME TO saved_history");
        try
        {
            var run = await Postgres.VerifyAsync();

            Assert.NotEqual(0, run.ExitCode);
        }
        finally
        {
            await Postgres.ArrangeAsync("""ALTER TABLE saved_history RENAME TO "__EFMigrationsHistory" """);
        }
    }

    [Fact]
    public async Task VerifyDatabase_UnknownMigrationAlongsideBaseline_Fails()
    {
        await Postgres.ArrangeAsync($"""INSERT INTO {History} VALUES ('future', '11')""");
        try
        {
            var run = await Postgres.VerifyAsync();

            Assert.NotEqual(0, run.ExitCode);
        }
        finally
        {
            await Postgres.ArrangeAsync($"""DELETE FROM {History} WHERE migration_id = 'future'""");
        }
    }

    [Fact]
    public async Task VerifyDatabase_MissingRuntimePrivilege_Fails()
    {
        await Postgres.ArrangeAsync("REVOKE UPDATE ON orders FROM billing_runtime");
        try
        {
            var run = await Postgres.VerifyAsync();

            Assert.NotEqual(0, run.ExitCode);
        }
        finally
        {
            await Postgres.ArrangeAsync("GRANT UPDATE ON orders TO billing_runtime");
        }
    }

    [Fact]
    public async Task VerifyDatabase_EmptyHistory_Fails()
    {
        await Postgres.ArrangeAsync($"""
            CREATE TABLE saved_billing_history AS TABLE {History};
            DELETE FROM {History}
            """);
        try
        {
            var run = await Postgres.VerifyAsync();

            Assert.NotEqual(0, run.ExitCode);
        }
        finally
        {
            await Postgres.ArrangeAsync($"""
                INSERT INTO {History} TABLE saved_billing_history;
                DROP TABLE saved_billing_history
                """);
        }
    }

    [Fact]
    public async Task Migrate_QuotedRuntimeRoleWithFormatCharacters_GrantsAccess()
    {
        const string role = "billing-{role}";
        await Postgres.ArrangeAsync($"""CREATE ROLE "{role}" """);
        try
        {
            var run = await Postgres.MigrateAsync(role: role);

            Assert.True(run.ExitCode == 0, run.Error);
            await using var runtime = new NpgsqlConnection(Postgres.ConnectionString);
            await runtime.OpenAsync(TestContext.Current.CancellationToken);
            await using var check = new NpgsqlCommand("SELECT has_table_privilege($1, 'orders', 'UPDATE')", runtime);
            check.Parameters.Add(new NpgsqlParameter<string> { TypedValue = role });
            Assert.Equal(true, await check.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await Postgres.ArrangeAsync($"""DROP OWNED BY "{role}"; DROP ROLE "{role}" """);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown-role")]
    [InlineData("billing_ddl")]
    public async Task Migrate_InvalidRuntimeRole_Fails(string? role)
    {
        var run = await Postgres.MigrateAsync(role: role);

        Assert.NotEqual(0, run.ExitCode);
    }

    [Fact]
    public async Task Migrate_UnknownHistory_LeavesExistingGrantsUnchanged()
    {
        await Postgres.ArrangeAsync($"""
            INSERT INTO {History} VALUES ('future', '11');
            REVOKE UPDATE ON orders FROM billing_runtime
            """);
        try
        {
            var run = await Postgres.MigrateAsync();

            Assert.NotEqual(0, run.ExitCode);
            await using var runtime = new NpgsqlConnection(Postgres.ConnectionString);
            await runtime.OpenAsync(TestContext.Current.CancellationToken);
            await using var check = new NpgsqlCommand("SELECT has_table_privilege('orders','UPDATE')", runtime);
            Assert.Equal(false, await check.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await Postgres.ArrangeAsync($"""
                DELETE FROM {History} WHERE migration_id = 'future';
                GRANT UPDATE ON orders TO billing_runtime
                """);
        }
    }

    [Theory]
    [InlineData("UPDATE (migration_id)")]
    [InlineData("INSERT (migration_id, product_version)")]
    public async Task VerifyDatabase_RuntimeCanWriteHistoryColumns_Fails(string privilege)
    {
        await Postgres.ArrangeAsync($"GRANT {privilege} ON {History} TO billing_runtime");
        try
        {
            var run = await Postgres.VerifyAsync();

            Assert.NotEqual(0, run.ExitCode);
        }
        finally
        {
            await Postgres.ArrangeAsync($"REVOKE {privilege} ON {History} FROM billing_runtime");
        }
    }

    [Fact]
    public async Task VerifyDatabase_RuntimeCanSwitchToDdlOwner_Fails()
    {
        await Postgres.ArrangeAsync("GRANT billing_ddl TO billing_runtime WITH INHERIT FALSE, SET TRUE");
        try
        {
            var run = await Postgres.VerifyAsync();

            Assert.NotEqual(0, run.ExitCode);
        }
        finally
        {
            await Postgres.ArrangeAsync("REVOKE billing_ddl FROM billing_runtime");
        }
    }

    [Fact]
    public async Task Delete_RuntimeRole_CannotWriteHistory()
    {
        await using var connection = new NpgsqlConnection(Postgres.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand($"DELETE FROM {History} WHERE false", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task Migrate_RepeatedRun_PreservesRuntimeData()
    {
        const string row = "migration-marker";
        await using var connection = new NpgsqlConnection(Postgres.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var seed = new NpgsqlCommand("""
            INSERT INTO providers (id, enabled, priority, currencies, updated_at)
            VALUES ($1, true, 1, ARRAY['EUR'], now())
            """, connection);
        seed.Parameters.Add(new NpgsqlParameter<string> { TypedValue = row });
        await seed.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        var run = await Postgres.MigrateAsync();

        Assert.Equal(0, run.ExitCode);
        await using var read = new NpgsqlCommand("SELECT id FROM providers", connection);
        Assert.Equal(row, await read.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }
}
