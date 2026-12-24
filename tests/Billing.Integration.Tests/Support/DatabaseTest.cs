namespace Billing.Integration.Tests.Support;

[Collection(DatabaseCollection.Name)]
public abstract class DatabaseTest(PostgresFixture postgres) : IAsyncLifetime
{
    protected PostgresFixture Postgres { get; } = postgres;

    public async ValueTask InitializeAsync() =>
        await Postgres.ResetAsync();

    public ValueTask DisposeAsync() =>
        ValueTask.CompletedTask;
}
