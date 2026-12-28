using Billing.Application.Payments.RefundChecks;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Payments.ProcessProviderEvents;

public sealed record ProcessProviderEventsCommand : ICommand<Result<ProviderEventsRun>>;

internal sealed class ProcessProviderEventsCommandHandler(
    ProviderEventProcessor processor,
    RefundReconciliation refunds,
    IProviderEventRepository events,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ICommandHandler<ProcessProviderEventsCommand, Result<ProviderEventsRun>>
{
    internal const int BatchSize = 10;

    internal static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(60);

    public async ValueTask<Result<ProviderEventsRun>> Handle(
        ProcessProviderEventsCommand command,
        CancellationToken cancellationToken
    )
    {
        var started = clock.UtcNow;
        await processor.ExpireHeldAsync(cancellationToken);
        var processed = 0L;
        var deferred = 0L;
        int? claimedCount;
        do
        {
            var lease = processor.NewLease();
            var claimed = await unitOfWork.ExecuteAsync(
                token => events.ClaimDueAsync(lease, BatchSize, token),
                cancellationToken
            );
            var batch = claimed switch
            {
                TransactionOutcome<ClaimedProviderEvents>.Committed committed => committed.Value,
                TransactionOutcome<ClaimedProviderEvents>.Conflicted
                    or TransactionOutcome<ClaimedProviderEvents>.Duplicated => null
            };
            if (batch is null)
                return new Failure.ConcurrentUpdate();

            processor.ReportUnreadable(batch.Unreadable);
            foreach (var claim in batch.Readable)
            {
                var outcome = await processor.ProcessAsync(claim, lease.Id, cancellationToken);
                processed += outcome is ProcessingOutcome.Settled ? 1 : 0;
                deferred += outcome is ProcessingOutcome.Deferred ? 1 : 0;
            }

            claimedCount = batch.Count;
        } while (claimedCount == BatchSize && clock.UtcNow - started < RunBudget);

        var reconciled = await refunds.RunAsync(cancellationToken);

        return reconciled.Map(run => new ProviderEventsRun(processed + run.Processed, deferred + run.RetryScheduled));
    }
}
