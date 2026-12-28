using Billing.Domain;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.AccountEvents.ReceiveAccountDeleted;

public sealed record ReceiveAccountDeletedCommand(EventId EventId, AccountId AccountId, DateTimeOffset OccurredAt)
    : ICommand<Result<bool>>;

internal sealed class ReceiveAccountDeletedCommandHandler(
    IAccountDeletionRepository deletions,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ICommandHandler<ReceiveAccountDeletedCommand, Result<bool>>
{
    public async ValueTask<Result<bool>> Handle(
        ReceiveAccountDeletedCommand command,
        CancellationToken cancellationToken
    )
    {
        var outcome = await unitOfWork.ExecuteAsync(
            token => deletions.RecordAsync(command.EventId, command.AccountId, command.OccurredAt, clock.UtcNow, token),
            cancellationToken
        );

        return outcome switch
        {
            TransactionOutcome<AccountDeletionResult>.Committed { Value: AccountDeletionResult.Applied } =>
                new Success<bool>(true),
            TransactionOutcome<AccountDeletionResult>.Committed { Value: AccountDeletionResult.AlreadyApplied } =>
                new Success<bool>(false),
            TransactionOutcome<AccountDeletionResult>.Committed { Value: AccountDeletionResult.Conflict }
                or TransactionOutcome<AccountDeletionResult>.Conflicted
                or TransactionOutcome<AccountDeletionResult>.Duplicated => new Failure.ConcurrentUpdate()
        };
    }
}
