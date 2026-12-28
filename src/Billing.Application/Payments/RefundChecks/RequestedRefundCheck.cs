using Billing.Application.Orders;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Mediator;

namespace Billing.Application.Payments.RefundChecks;

internal sealed record RequestedConfirmation(ProviderEventId EventId, ManualRefundReason Reason)
{
    internal bool Matches(ProviderRefundObservation observation) =>
        observation switch
        {
            ProviderRefundObservation.Confirmed confirmed => confirmed.EventId == EventId,
            ProviderRefundObservation.Rejected rejected => rejected.EventId == EventId,
            _ => false
        };

    public override string ToString() => nameof(RequestedConfirmation);
}

internal sealed record RefundCheckAuthorization(
    WriteOperator Operator,
    DateTimeOffset UpdatedAt,
    RequestedConfirmation? Confirmation
);

internal sealed class RequestedRefundCheck(
    IEnumerable<IPaymentRefundStatus> adapters,
    IOrderRepository orders,
    IRefundCheckRepository checks,
    RefundReconciliation reconciliation,
    RefundEvidenceRecorder evidence,
    ProviderEventProcessor processor,
    IUnitOfWork unitOfWork,
    TimeProvider clock
)
{
    public async ValueTask<Result<Unit>> RunAsync(
        RefundAttemptReference attempt,
        WriteOperator actor,
        RequestedConfirmation? confirmation,
        CancellationToken cancellationToken
    )
    {
        var outcome = await unitOfWork.TryExecuteAsync<Result<Reservation>>(
            token => ReserveAsync(attempt, actor, token),
            cancellationToken
        );
        if (outcome is TransactionOutcome<Result<Reservation>>.Refused refused && refused.Value is Failure failure)
            return failure;
        if (outcome is not TransactionOutcome<Result<Reservation>>.Committed committed
            || committed.Value is not Success<Reservation> { Value: var reserved })
            return new Failure.ConcurrentUpdate();

        var observation = await reconciliation.ObserveAsync(
            reserved.Adapter,
            reserved.Claim,
            RefundReconciliation.ReadTimeout,
            cancellationToken
        );
        if (observation is null)
            return new Failure.ConcurrentUpdate();

        var authorization = new RefundCheckAuthorization(actor, reserved.Version, confirmation);
        var result = await evidence.RecordAsync(
            reserved.Adapter.Id,
            reserved.Claim.Request,
            observation,
            reserved.Claim.Lease,
            cancellationToken,
            authorization
        );
        if (result == RefundDecision.Denied)
            return new Failure.RefundOperatorDenied();
        if (result is RefundDecision.Conflict or RefundDecision.Ignored)
            return new Failure.ConcurrentUpdate();
        if (result == RefundDecision.Queued && observation is ProviderRefundObservation.Confirmed proof)
            await processor.AttemptAsync(reserved.Adapter.Id, proof.EventId, cancellationToken);

        if (confirmation is not null && result is RefundDecision.Pending or RefundDecision.Review)
            return new Failure.RefundPending();

        return new Success<Unit>(Unit.Value);
    }

    private async Task<TransactionStep<Result<Reservation>>> ReserveAsync(
        RefundAttemptReference attempt,
        WriteOperator actor,
        CancellationToken cancellationToken
    )
    {
        var order = await orders.LoadForRefundAsync(attempt.OrderId, cancellationToken);
        if (order is null)
            return Refuse(new Failure.OrderNotFound());
        if (!actor.CanWrite(clock.UtcNow))
            return Refuse(new Failure.RefundOperatorDenied());
        if (order.UpdatedAt != attempt.UpdatedAt || !order.IsCurrentRefund(attempt.Sequence))
            return Refuse(new Failure.ConcurrentUpdate());

        var adapter = adapters.SingleOrDefault(candidate => candidate.Id == order.ProviderId);
        if (adapter is null)
            return Refuse(new Failure.ProviderUnavailable());

        var now = clock.UtcNow;
        var lease = new EventLease(new LeaseId(clock.NewGuid()), now, now + RefundReconciliation.LeaseDuration);
        var reserved = await checks.ReserveAsync(adapter.Id, adapter.MinimumInterval, lease, cancellationToken);
        now = clock.UtcNow;
        if (!actor.CanWrite(now))
            return Refuse(new Failure.RefundOperatorDenied());
        if (!reserved || !order.TryClaimRequestedCheck(attempt.Sequence, lease.Id, now, lease.Until))
            return Refuse(new Failure.RefundPending());

        var request = new ProviderRefundRequest(
            order.Id,
            attempt.Sequence,
            order.CheckoutId,
            order.ProviderOrderId,
            order.Price
        );
        var claim = new RefundCheckClaim(adapter.Id, request, lease.Id);
        var reservation = new Reservation(adapter, claim, order.UpdatedAt);

        return TransactionStep<Result<Reservation>>.CommitStep.Create(new Success<Reservation>(reservation));
    }

    private static TransactionStep<Result<Reservation>> Refuse(Failure failure) =>
        TransactionStep<Result<Reservation>>.RollbackStep.Create(failure);

    private sealed record Reservation(IPaymentRefundStatus Adapter, RefundCheckClaim Claim, DateTimeOffset Version);
}
