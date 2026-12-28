using Billing.Domain.Extensions;
using Mediator;
using Microsoft.Extensions.Logging;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Payments.RetryReviewEvent;

public sealed record RetryReviewEventCommand(EventId EventId, DateTimeOffset UpdatedAt, WriteOperator Operator)
    : ICommand<Result<Unit>>
{
    public override string ToString() => nameof(RetryReviewEventCommand);
}

internal sealed partial class RetryReviewEventCommandHandler(
    IProviderEventRepository events,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<RetryReviewEventCommandHandler> logger
) : ICommandHandler<RetryReviewEventCommand, Result<Unit>>
{
    public async ValueTask<Result<Unit>> Handle(
        RetryReviewEventCommand command,
        CancellationToken cancellationToken
    )
    {
        var outcome = await unitOfWork.TryExecuteAsync<Result<Unit>>(
            token => ReturnToQueueAsync(command, token),
            cancellationToken
        );
        if (outcome is TransactionOutcome<Result<Unit>>.Committed)
            LogReturned(command.EventId);

        Result<Unit> result = outcome switch
        {
            TransactionOutcome<Result<Unit>>.Committed committed => committed.Value,
            TransactionOutcome<Result<Unit>>.Refused refused => refused.Value,
            TransactionOutcome<Result<Unit>>.Conflicted or TransactionOutcome<Result<Unit>>.Duplicated =>
                new Failure.ConcurrentUpdate()
        };

        return result;
    }

    private async Task<TransactionStep<Result<Unit>>> ReturnToQueueAsync(
        RetryReviewEventCommand command,
        CancellationToken cancellationToken
    )
    {
        var state = await events.FindStateAsync(command.EventId, cancellationToken);
        if (state is null)
            return Refused(new Failure.EventNotFound());

        if (state.Status != ProviderEventStatus.Review)
            return Refused(new Failure.EventNotInReview());

        if (state.Reason == ReviewReason.Unreadable || state.SetAsideAt is null)
            return Refused(new Failure.EventUnreadable());

        var expected = command.UpdatedAt.ToStoredPrecision();
        if (state.SetAsideAt != expected)
            return Refused(new Failure.ConcurrentUpdate());

        var locked = await events.LockStateAsync(command.EventId, cancellationToken);
        var conflict = locked?.Reason == ReviewReason.ProviderOrderConflict
            && await events.ConflictsWithRejectionAsync(command.EventId, cancellationToken);
        var now = clock.UtcNow;
        if (!command.Operator.CanWrite(now))
            return Refused(new Failure.WriteOperatorDenied());

        if (locked != state)
            return Refused(new Failure.ConcurrentUpdate());

        if (conflict)
            return Refused(new Failure.EventConflictsWithRejection());

        var returned = await events.ReturnToQueueAsync(command.EventId, expected, now, cancellationToken);

        return returned
            ? TransactionStep<Result<Unit>>.CommitStep.Create(new Success<Unit>(Unit.Value))
            : Refused(new Failure.ConcurrentUpdate());
    }

    private static TransactionStep<Result<Unit>> Refused(Failure failure) =>
        TransactionStep<Result<Unit>>.RollbackStep.Create(failure);

    [LoggerMessage(LogLevel.Information, "Event {StoredEventId} returned to the processing queue")]
    private partial void LogReturned(EventId storedEventId);
}
