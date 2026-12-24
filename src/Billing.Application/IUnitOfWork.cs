namespace Billing.Application;

public interface IUnitOfWork
{
    Task<TransactionOutcome<T>.CommitOutcome> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken
    );

    Task<TransactionOutcome<T>> TryExecuteAsync<T>(
        Func<CancellationToken, Task<TransactionStep<T>>> action,
        CancellationToken cancellationToken
    );
}
