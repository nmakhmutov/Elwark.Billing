namespace Billing.Application.Tests.Support;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public bool LosesPlainCommits { get; set; }

    public bool LosesToDuplicate { get; set; }

    public async Task<TransactionOutcome<T>.CommitOutcome> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken
    )
    {
        if (LosesPlainCommits)
            return new TransactionOutcome<T>.Conflicted();

        var value = await action(cancellationToken);

        return TransactionOutcome<T>.Committed.Create(value);
    }

    public async Task<TransactionOutcome<T>> TryExecuteAsync<T>(
        Func<CancellationToken, Task<TransactionStep<T>>> action,
        CancellationToken cancellationToken
    )
    {
        if (LosesToDuplicate)
            return new TransactionOutcome<T>.Duplicated();

        var step = await action(cancellationToken);

        return step switch
        {
            TransactionStep<T>.CommitStep commit => TransactionOutcome<T>.Committed.Create(commit.Value),
            TransactionStep<T>.RollbackStep rollback => TransactionOutcome<T>.Refused.Create(rollback.Value)
        };
    }
}
