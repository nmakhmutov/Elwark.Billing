using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;

namespace Billing.Application.Payments.RefundChecks;

internal sealed class RefundReconciliation(
    IEnumerable<IPaymentRefundStatus> adapters,
    IRefundCheckRepository checks,
    RefundEvidenceRecorder evidence,
    ProviderEventProcessor processor,
    IUnitOfWork unitOfWork,
    TimeProvider clock
)
{
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);
    private const int PerProviderLimit = 10;

    public async Task<Result<ProcessProviderEvents.ProviderEventsRun>> RunAsync(CancellationToken cancellationToken)
    {
        var deadline = clock.UtcNow + Budget;
        var settled = 0L;
        var deferred = 0L;
        foreach (var adapter in adapters)
        {
            for (var count = 0; count < PerProviderLimit && clock.UtcNow < deadline; count++)
            {
                var now = clock.UtcNow;
                var lease = new EventLease(new LeaseId(clock.NewGuid()), now, now + LeaseDuration);
                var outcome = await unitOfWork.ExecuteAsync(token =>
                    checks.ClaimAsync(adapter.Id, adapter.MinimumInterval, lease, token), cancellationToken);
                if (outcome is not TransactionOutcome<RefundCheckClaim?>.Committed committed)
                    return new Failure.ConcurrentUpdate();
                if (committed.Value is not { } claim)
                    break;

                var remaining = deadline - clock.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    break;
                var observation = await ObserveAsync(adapter, claim, remaining, cancellationToken);
                if (observation is null)
                    continue;

                var recorded = await evidence.RecordAsync(
                    adapter.Id,
                    claim.Request,
                    observation,
                    lease.Id,
                    cancellationToken
                );
                if (recorded == RefundDecision.Conflict)
                    return new Failure.ConcurrentUpdate();
                if (recorded == RefundDecision.Queued && observation is ProviderRefundObservation.Confirmed proof)
                {
                    var processed = await processor.AttemptAsync(adapter.Id, proof.EventId, cancellationToken);
                    settled += processed is ProcessingOutcome.Settled ? 1 : 0;
                    deferred += processed is ProcessingOutcome.Deferred ? 1 : 0;
                }
            }
        }

        return new Success<ProcessProviderEvents.ProviderEventsRun>(new(settled, deferred));
    }

    internal async Task<ProviderRefundObservation?> ObserveAsync(
        IPaymentRefundStatus adapter,
        RefundCheckClaim claim,
        TimeSpan remaining,
        CancellationToken cancellationToken
    )
    {
        var observation = await ReadAsync(adapter, claim.Request, remaining, cancellationToken);
        var delay = observation is ProviderRefundObservation.Throttled throttled
            && throttled.RetryAfter > adapter.MinimumInterval ? throttled.RetryAfter : adapter.MinimumInterval;
        var completed = await unitOfWork.ExecuteAsync(
            token => checks.CompleteAsync(adapter.Id, claim.Lease, delay, token),
            cancellationToken
        );

        return completed is TransactionOutcome<bool>.Committed { Value: true } ? observation : null;
    }

    private async Task<ProviderRefundObservation> ReadAsync(
        IPaymentRefundStatus adapter,
        ProviderRefundRequest request,
        TimeSpan remaining,
        CancellationToken cancellationToken
    )
    {
        using var budget = new CancellationTokenSource(remaining < ReadTimeout ? remaining : ReadTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(budget.Token, cancellationToken);
        try
        {
            var response = await adapter.ReadAsync(request, linked.Token).WaitAsync(linked.Token);

            return response ?? new ProviderRefundObservation.Unavailable();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new ProviderRefundObservation.Unavailable();
        }
    }
}
