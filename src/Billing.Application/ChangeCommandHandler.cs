using Mediator;

namespace Billing.Application;

internal abstract class ChangeCommandHandler<TCommand>(IUnitOfWork unitOfWork)
    : ICommandHandler<TCommand, Result<Unit>>
    where TCommand : ICommand<Result<Unit>>
{
    public async ValueTask<Result<Unit>> Handle(TCommand command, CancellationToken cancellationToken)
    {
        var outcome = await unitOfWork.TryExecuteAsync<Result<Unit>>(
            token => ApplyAsync(command, token),
            cancellationToken
        );

        Result<Unit> result = outcome switch
        {
            TransactionOutcome<Result<Unit>>.Committed committed => committed.Value,
            TransactionOutcome<Result<Unit>>.Refused refused => refused.Value,
            TransactionOutcome<Result<Unit>>.Conflicted => new Failure.ConcurrentUpdate(),
            TransactionOutcome<Result<Unit>>.Duplicated =>
                await ResolveDuplicateAsync(command, cancellationToken)
        };

        return result;
    }

    protected virtual Task<Failure> ResolveDuplicateAsync(TCommand command, CancellationToken cancellationToken) =>
        Task.FromResult<Failure>(new Failure.ConcurrentUpdate());

    protected static TransactionStep<Result<Unit>> Applied() =>
        TransactionStep<Result<Unit>>.CommitStep.Create(new Success<Unit>(Unit.Value));

    protected static TransactionStep<Result<Unit>> Refused(Failure failure) =>
        TransactionStep<Result<Unit>>.RollbackStep.Create(failure);

    protected abstract Task<TransactionStep<Result<Unit>>> ApplyAsync(
        TCommand command,
        CancellationToken cancellationToken
    );
}
