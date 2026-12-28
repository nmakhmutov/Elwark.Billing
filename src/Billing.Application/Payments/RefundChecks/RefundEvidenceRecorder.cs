using Billing.Application.Orders;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;

namespace Billing.Application.Payments.RefundChecks;

internal enum RefundDecision { Ignored, Pending, Rejected, Queued, Review, Conflict, Denied, Confirmed }

internal sealed class RefundEvidenceRecorder(
    IOrderRepository orders,
    IProviderEventRepository events,
    IUnitOfWork unitOfWork,
    TimeProvider clock
)
{
    public async Task<RefundDecision> RecordAsync(
        ProviderId provider,
        ProviderRefundRequest request,
        ProviderRefundObservation observation,
        LeaseId? lease,
        CancellationToken cancellationToken,
        RefundCheckAuthorization? authorization = null
    )
    {
        var saved = await unitOfWork.TryExecuteAsync<RefundDecision>(
            token => RecordLockedAsync(provider, request, observation, lease, token, authorization),
            cancellationToken
        );

        return saved switch
        {
            TransactionOutcome<RefundDecision>.Committed commit => commit.Value,
            TransactionOutcome<RefundDecision>.Refused refused => refused.Value,
            TransactionOutcome<RefundDecision>.Conflicted or TransactionOutcome<RefundDecision>.Duplicated =>
                RefundDecision.Conflict
        };
    }

    private async Task<TransactionStep<RefundDecision>> RecordLockedAsync(
        ProviderId provider,
        ProviderRefundRequest request,
        ProviderRefundObservation observation,
        LeaseId? lease,
        CancellationToken cancellationToken,
        RefundCheckAuthorization? authorization = null
    )
    {
        await orders.LockAsync(provider, request.ProviderOrderId, cancellationToken);
        var order = await orders.LoadAsync(request.OrderId, cancellationToken);
        if (order is null || !order.IsCurrentRefund(request.Sequence)
            || lease is { } owner && !order.OwnsRefundCheck(request.Sequence, owner, clock.UtcNow)
            || authorization is not null && (lease is null || order.UpdatedAt != authorization.UpdatedAt))
            return TransactionStep<RefundDecision>.RollbackStep.Create(RefundDecision.Ignored);
        if (authorization is not null && !authorization.Operator.CanWrite(clock.UtcNow))
            return TransactionStep<RefundDecision>.RollbackStep.Create(RefundDecision.Denied);
        if (authorization is null && order.RefundCheckStatus != RefundCheckStatus.Waiting
            && !(order.RefundCheckStatus == RefundCheckStatus.Review
                && observation is ProviderRefundObservation.Confirmed))
            return TransactionStep<RefundDecision>.RollbackStep.Create(RefundDecision.Ignored);

        var expiry = order.RefundLeaseUntil;
        if (authorization?.Confirmation is { } confirmation && !confirmation.Matches(observation)
            || authorization is { Confirmation: null } && order.RefundCheckStatus == RefundCheckStatus.Review)
            observation = new ProviderRefundObservation.NotFound();

        var decision = await ApplyAsync(order, provider, request, observation, authorization, cancellationToken);
        var now = clock.UtcNow;
        if (lease is not null && expiry <= now)
            return TransactionStep<RefundDecision>.RollbackStep.Create(RefundDecision.Ignored);
        if (authorization is not null && !authorization.Operator.CanWrite(now))
            return TransactionStep<RefundDecision>.RollbackStep.Create(RefundDecision.Denied);
        if (lease is not null && order.RefundCheckLease == lease)
            order.FinishOpenCheck(now);

        return TransactionStep<RefundDecision>.CommitStep.Create(decision);
    }

    private async Task<RefundDecision> ApplyAsync(
        Order order,
        ProviderId provider,
        ProviderRefundRequest request,
        ProviderRefundObservation observation,
        RefundCheckAuthorization? authorization,
        CancellationToken cancellationToken
    )
    {
        var mismatch = observation switch
        {
            ProviderRefundObservation.Confirmed proofOfPayment =>
                Compare(provider, request, proofOfPayment.Provider, proofOfPayment.Reference),
            ProviderRefundObservation.Rejected rejection =>
                Compare(provider, request, rejection.Provider, rejection.Reference),
            _ => null
        };
        if (mismatch is not null)
        {
            order.ReviewRefund(mismatch.Value, clock.UtcNow);

            return RefundDecision.Review;
        }

        var recorded = order.ManualRefundAttempts.Single(item => item.Sequence == request.Sequence).ConfirmationId;
        if (recorded is { } previous
            && (observation is not ProviderRefundObservation.Confirmed current || previous != current.EventId))
            return RefundDecision.Pending;

        var evidenceId = observation switch
        {
            ProviderRefundObservation.Confirmed accepted => accepted.EventId,
            ProviderRefundObservation.Rejected declined => declined.EventId,
            _ => null
        };
        if (evidenceId is { IsEmpty: false } confirmationId)
        {
            await events.LockEventAsync(provider, confirmationId, cancellationToken);
            var inUse = await events.IsConfirmationInUseAsync(
                provider,
                confirmationId,
                request.OrderId,
                request.Sequence,
                cancellationToken
            );
            if (inUse)
            {
                order.ReviewRefund(RefundReviewReason.EventConflict, clock.UtcNow);

                return RefundDecision.Review;
            }
        }

        if (observation is ProviderRefundObservation.Confirmed proof)
        {
            var result = await ConfirmAsync(order, request, proof, authorization, cancellationToken);

            return result;
        }

        if (observation is ProviderRefundObservation.Rejected rejectedProof)
        {
            var unresolved = await events.HasUnsettledReversalAsync(
                provider,
                request.ProviderOrderId,
                request.CheckoutId,
                cancellationToken
            );
            if (unresolved || order.Status != OrderStatus.Paid || rejectedProof.EventId is { IsEmpty: true }
                || rejectedProof.EventId is { } id && await events.ExistsAsync(provider, id, cancellationToken))
            {
                order.ReviewRefund(RefundReviewReason.ConflictingReversal, clock.UtcNow);

                return RefundDecision.Review;
            }

            RecordConfirmation(order, request.Sequence, authorization);
            order.ResolveManualRefund(
                request.Sequence,
                ManualRefundOutcome.Rejected,
                clock.UtcNow,
                rejectedProof.EventId
            );

            return RefundDecision.Rejected;
        }

        if (order.RefundCheckLease is null && observation is ProviderRefundObservation.Pending)
            order.ResolveManualRefund(request.Sequence, ManualRefundOutcome.Accepted, clock.UtcNow);

        return RefundDecision.Pending;
    }

    private async Task<RefundDecision> ConfirmAsync(
        Order order,
        ProviderRefundRequest request,
        ProviderRefundObservation.Confirmed proof,
        RefundCheckAuthorization? authorization,
        CancellationToken cancellationToken
    )
    {
        if (proof.Reason != ReversalReason.Refund || proof.EventId.IsEmpty
            || order.ReversalReason == ReversalReason.Chargeback
            || await events.HasOtherReversalAsync(
                proof.Provider,
                request.ProviderOrderId,
                request.CheckoutId,
                proof.EventId,
                cancellationToken
            ))
        {
            order.ReviewRefund(RefundReviewReason.ConflictingReversal, clock.UtcNow);

            return RefundDecision.Review;
        }

        var reversal = PaymentNotification.Reversed.Create(
            proof.EventId,
            request.ProviderOrderId,
            request.Amount,
            request.CheckoutId,
            ReversalReason.Refund,
            request.Sequence
        );
        var staged = await events.StageRefundAsync(proof.Provider, reversal, clock.UtcNow, cancellationToken);
        if (staged == RefundEventStage.Queued)
        {
            RecordConfirmation(order, request.Sequence, authorization);
            order.AwaitRefundEvent(request.Sequence, clock.UtcNow);

            return RefundDecision.Queued;
        }

        if (staged == RefundEventStage.Processed)
        {
            var unsettled = await events.HasUnsettledReversalAsync(
                proof.Provider,
                request.ProviderOrderId,
                request.CheckoutId,
                cancellationToken
            );
            if (!unsettled && order.Status == OrderStatus.Reversed && order.ReversalReason == ReversalReason.Refund)
            {
                if (authorization?.Confirmation is { } confirmation)
                    order.RecordRefundConfirmation(
                        request.Sequence,
                        confirmation.EventId,
                        authorization.Operator.ActorId,
                        confirmation.Reason,
                        clock.UtcNow
                    );
                order.ConfirmProcessedRefund(request.Sequence, clock.UtcNow);

                return order.RefundCheckStatus == RefundCheckStatus.None
                    ? RefundDecision.Confirmed
                    : RefundDecision.Pending;
            }

            return RefundDecision.Pending;
        }

        order.ReviewRefund(RefundReviewReason.EventConflict, clock.UtcNow);

        return RefundDecision.Review;
    }

    private void RecordConfirmation(Order order, int sequence, RefundCheckAuthorization? authorization)
    {
        if (authorization?.Confirmation is not { } confirmation)
            return;

        order.RecordRefundConfirmation(
            sequence,
            confirmation.EventId,
            authorization.Operator.ActorId,
            confirmation.Reason,
            clock.UtcNow
        );
        order.ResumeVerifiedRefund(sequence, clock.UtcNow);
    }

    private static RefundReviewReason? Compare(
        ProviderId provider, ProviderRefundRequest expected, ProviderId observed, ProviderRefundRequest actual
    )
    {
        if (actual is null || provider != observed || expected.OrderId != actual.OrderId
            || expected.Sequence != actual.Sequence || expected.CheckoutId != actual.CheckoutId
            || expected.ProviderOrderId != actual.ProviderOrderId)
            return RefundReviewReason.PaymentMismatch;

        return expected.Amount == actual.Amount ? null : RefundReviewReason.AmountMismatch;
    }
}
