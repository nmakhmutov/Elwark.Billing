using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Support;

internal sealed class BlockingTransaction : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;
    private readonly IDbContextTransaction _transaction;

    private BlockingTransaction(AsyncServiceScope scope, IDbContextTransaction transaction)
    {
        _scope = scope;
        _transaction = transaction;
    }

    public static async Task<BlockingTransaction> StartAsync(
        PostgresFixture postgres,
        Func<BillingDbContext, CancellationToken, Task> hold
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scope = postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await hold(context, cancellationToken);

        return new BlockingTransaction(scope, transaction);
    }

    public Task CommitAsync() =>
        _transaction.CommitAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _transaction.DisposeAsync();
        await _scope.DisposeAsync();
    }
}
