namespace Billing.Integration.Tests.Support;

[Collection(DatabaseCollection.Name)]
public abstract class DatabaseTest(PostgresFixture postgres) : IAsyncLifetime
{
    protected PostgresFixture Postgres { get; } = postgres;

    public virtual async ValueTask InitializeAsync() =>
        await Postgres.ResetAsync();

    public virtual ValueTask DisposeAsync() =>
        ValueTask.CompletedTask;
}
