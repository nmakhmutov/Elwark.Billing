using System.Data.Common;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Billing.Infrastructure.Persistence;

internal sealed partial class OwnedTransaction(IDbContextTransaction transaction, ILogger<UnitOfWork> logger)
    : IAsyncDisposable
{
    private bool _commitStarted;

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        _commitStarted = true;
        await transaction.CommitAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        var rollbackFailure = _commitStarted
            ? null
            : await FailureOfAsync(() => transaction.RollbackAsync(CancellationToken.None));
        var disposalFailure = await FailureOfAsync(() => transaction.DisposeAsync().AsTask());
        if ((rollbackFailure ?? disposalFailure) is { } failure)
            LogCleanupFailure(failure.GetType().Name, (failure as DbException)?.SqlState);
    }

    private static async Task<Exception?> FailureOfAsync(Func<Task> cleanup)
    {
        try
        {
            await cleanup();

            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    [LoggerMessage(LogLevel.Warning, "Transaction cleanup failed with {ExceptionType} and SQL state {SqlState}")]
    private partial void LogCleanupFailure(string exceptionType, string? sqlState);
}
