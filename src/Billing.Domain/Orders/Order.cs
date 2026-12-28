using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.Orders.Events;

namespace Billing.Domain.Orders;

public sealed class Order : AggregateRoot
{
    public static readonly TimeSpan RefundReviewAge = TimeSpan.FromHours(24);
    private readonly List<ManualRefundAttempt> _manualRefundAttempts = [];

    private Order()
    {
    }

    public OrderId Id { get; private set; }

    public CheckoutId CheckoutId { get; private set; }

    public ProductId ProductId { get; private set; }

    public AccountId? AccountId { get; private set; }

    public SkuId Sku { get; private set; }

    public PriceId PriceId { get; private set; }

    public Money Price { get; private set; }

    public SkuAttributes Attributes { get; private set; } = SkuAttributes.None;

    public ProviderId ProviderId { get; private set; }

    public ProviderItem ProviderItem { get; private set; }

    public ProviderOrderId ProviderOrderId { get; private set; }

    public OrderStatus Status { get; private set; }

    public ReversalReason? ReversalReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PurchasedAt { get; private set; }

    public DateTimeOffset? ReversedAt { get; private set; }

    public DateTimeOffset? RefundRequestedAt { get; private set; }

    public RefundCheckStatus RefundCheckStatus { get; private set; }

    public RefundReviewReason? RefundReviewReason { get; private set; }

    public DateTimeOffset? NextRefundCheckAt { get; private set; }

    public DateTimeOffset? LastRefundCheckAt { get; private set; }

    public LeaseId? RefundCheckLease { get; private set; }

    public DateTimeOffset? RefundLeaseUntil { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<ManualRefundAttempt> ManualRefundAttempts => _manualRefundAttempts.AsReadOnly();

    public static Order Open(OrderId id, Checkout checkout, ProviderOrderId providerOrderId, DateTimeOffset now)
    {
        if (id.IsEmpty || providerOrderId.IsEmpty)
            throw OrderException.IdentityRequired();

        var createdAt = now.ToStoredPrecision();

        return new Order
        {
            Id = id,
            CheckoutId = checkout.Id,
            ProductId = checkout.ProductId,
            AccountId = checkout.AccountId,
            Sku = checkout.Sku,
            PriceId = checkout.PriceId,
            Price = checkout.Price,
            Attributes = checkout.Attributes,
            ProviderId = checkout.ProviderId,
            ProviderItem = checkout.ProviderItem,
            ProviderOrderId = providerOrderId,
            Status = OrderStatus.Pending,
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };
    }

    public OrderPaymentResult Pay(DateTimeOffset now, bool notifyProduct = true)
    {
        if (Status == OrderStatus.Paid)
            return new OrderPaymentResult.AlreadyPaid();

        if (Status == OrderStatus.Reversed)
            return new OrderPaymentResult.AlreadyReversed();

        Status = OrderStatus.Paid;
        PurchasedAt = now.ToStoredPrecision();
        UpdatedAt = PurchasedAt.Value;
        if (notifyProduct && AccountId is { } accountId)
            Raise(new OrderEvent.PurchaseCompleted(Id, accountId, Sku, Attributes, Price, UpdatedAt));

        return new OrderPaymentResult.Paid();
    }

    public OrderDeclineResult Decline(DateTimeOffset now)
    {
        if (Status == OrderStatus.Paid)
            return new OrderDeclineResult.AlreadyPaid();

        if (Status == OrderStatus.Reversed)
            return new OrderDeclineResult.AlreadyReversed();

        if (Status == OrderStatus.Declined)
            return new OrderDeclineResult.AlreadyDeclined();

        Status = OrderStatus.Declined;
        UpdatedAt = now.ToStoredPrecision();

        return new OrderDeclineResult.Declined();
    }

    public OrderReversalResult Reverse(
        Money amount,
        ReversalReason reason,
        DateTimeOffset now,
        bool notifyProduct = true,
        int? refundSequence = null
    )
    {
        if (reason is not (Orders.ReversalReason.Refund or Orders.ReversalReason.Chargeback))
            throw OrderException.ReasonRequired();

        if (amount != Price)
        {
            ReviewRefund(Orders.RefundReviewReason.AmountMismatch, now);

            return new OrderReversalResult.AmountMismatch();
        }

        if (Status == OrderStatus.Reversed)
        {
            if (reason == ReversalReason)
                return new OrderReversalResult.AlreadyReversed();

            ReviewRefund(Orders.RefundReviewReason.ConflictingReversal, now);

            return new OrderReversalResult.ConflictingReversal();
        }

        var purchased = Status == OrderStatus.Paid;
        if (RefundCheckStatus != RefundCheckStatus.None)
        {
            var associated = refundSequence == _manualRefundAttempts.Count
                || refundSequence is null && _manualRefundAttempts.Count == 1;
            if (!associated && refundSequence is null && reason == Orders.ReversalReason.Refund)
                ReviewRefund(Orders.RefundReviewReason.AmbiguousAttempt, now);
            else if (!associated || reason == Orders.ReversalReason.Chargeback || RefundCheckStatus == RefundCheckStatus.Review)
                ReviewRefund(Orders.RefundReviewReason.ConflictingReversal, now);
            else
                CompleteRefund(ManualRefundOutcome.Confirmed, now);
        }
        Status = OrderStatus.Reversed;
        ReversalReason = reason;
        ReversedAt = now.ToStoredPrecision();
        if (RefundRequestedAt is null)
            UpdatedAt = ReversedAt.Value;
        else
            Touch(now);
        if (purchased && AccountId is not null && notifyProduct)
            Raise(new OrderEvent.PurchaseReversed(Id, reason, ReversedAt.Value));

        return new OrderReversalResult.Applied();
    }

    public bool HasSettled => Status == OrderStatus.Reversed && RefundCheckStatus == RefundCheckStatus.None
        || Status == OrderStatus.Paid && RefundRequestedAt is null
            && _manualRefundAttempts.All(attempt => attempt.Outcome == ManualRefundOutcome.Rejected);

    public void DetachBuyer(DateTimeOffset now)
    {
        if (!HasSettled)
            throw OrderException.UnsettledOrder();

        if (AccountId is null)
            return;

        RestrictBuyerData(now);
        AccountId = null;
        Touch(now);
    }

    public void RestrictBuyerData(DateTimeOffset now)
    {
        if (AccountId is not { } buyer)
            return;

        var changed = !Attributes.Equals(SkuAttributes.None);
        foreach (var attempt in _manualRefundAttempts)
        {
            var previous = attempt.Reason;
            var confirmation = attempt.ConfirmationReason;
            attempt.RemoveBuyerReference(buyer);
            changed |= !ReferenceEquals(previous, attempt.Reason)
                || !ReferenceEquals(confirmation, attempt.ConfirmationReason);
        }

        if (changed)
        {
            Attributes = SkuAttributes.None;
            var changedAt = now.ToStoredPrecision();
            UpdatedAt = changedAt > UpdatedAt ? changedAt : UpdatedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
        }
    }

    public OrderRefundResult RequestRefund(DateTimeOffset now)
    {
        if (Status == OrderStatus.Reversed)
            return new OrderRefundResult.AlreadyReversed();

        if (Status != OrderStatus.Paid)
            return new OrderRefundResult.NotPaid();

        if (RefundRequestedAt is not null)
            return new OrderRefundResult.Outstanding();

        RefundRequestedAt = now.ToStoredPrecision();
        RefundCheckStatus = RefundCheckStatus.Waiting;
        NextRefundCheckAt = RefundRequestedAt.Value.AddMinutes(1);
        LastRefundCheckAt = null;
        Touch(now);

        return new OrderRefundResult.Requested();
    }

    public void ClaimRefundCheck(LeaseId lease, DateTimeOffset now, DateTimeOffset until)
    {
        if (lease == default || until <= now || RefundCheckStatus != RefundCheckStatus.Waiting
            || NextRefundCheckAt is not { } due || due > now || RefundLeaseUntil > now)
            throw OrderException.InvalidRefundCheck();

        ReserveCheck(lease, now, until);
    }

    public bool TryClaimRequestedCheck(int sequence, LeaseId lease, DateTimeOffset now, DateTimeOffset until)
    {
        if (!IsCurrentRefund(sequence) || lease == default || until.ToStoredPrecision() <= now
            || RefundLeaseUntil > now)
            return false;

        ReserveCheck(lease, now, until);

        return true;
    }

    private void ReserveCheck(LeaseId lease, DateTimeOffset now, DateTimeOffset until)
    {
        RefundCheckLease = lease;
        RefundLeaseUntil = until.ToStoredPrecision();
        Touch(now);
    }

    public bool OwnsRefundCheck(int sequence, LeaseId lease, DateTimeOffset now) =>
        IsCurrentRefund(sequence)
        && RefundCheckLease == lease && RefundLeaseUntil > now;

    public bool IsCurrentRefund(int sequence) =>
        sequence > 0 && sequence == _manualRefundAttempts.Count && RefundCheckStatus != RefundCheckStatus.None;

    public void DeferRefundCheck(DateTimeOffset now)
    {
        if (RefundRequestedAt is not { } requested || RefundCheckStatus != RefundCheckStatus.Waiting)
            throw OrderException.InvalidRefundCheck();

        var elapsed = now - requested;
        var due = elapsed.TotalMinutes switch
        {
            < 1 => requested.AddMinutes(1),
            < 5 => requested.AddMinutes(5),
            < 15 => requested.AddMinutes(15),
            < 60 => requested.AddHours(1),
            _ => requested.AddHours(1 + 6 * (1 + (long)(elapsed.TotalHours - 1) / 6))
        };
        LastRefundCheckAt = now.ToStoredPrecision();
        NextRefundCheckAt = due;
        RefundCheckLease = null;
        RefundLeaseUntil = null;
        Touch(now);
    }

    public void FinishOpenCheck(DateTimeOffset now)
    {
        if (RefundCheckStatus == RefundCheckStatus.Waiting)
        {
            DeferRefundCheck(now);

            return;
        }

        if (RefundCheckStatus == RefundCheckStatus.None)
            throw OrderException.InvalidRefundCheck();

        UpdateCheck(RefundCheckStatus, now);
    }

    public void RecordRefundConfirmation(
        int sequence,
        ProviderEventId confirmationId,
        AccountId actor,
        ManualRefundReason reason,
        DateTimeOffset now
    )
    {
        if (!IsCurrentRefund(sequence) || confirmationId.IsEmpty || actor == default || reason is null)
            throw OrderException.InvalidRefundCheck();

        var attempt = _manualRefundAttempts.Single(item => item.Sequence == sequence);
        if (attempt.ConfirmationId is { } previous)
        {
            if (previous != confirmationId)
                throw OrderException.InvalidRefundCheck();

            return;
        }

        var safeReason = AccountId is { } buyer ? reason.WithoutBuyer(buyer) : reason;
        attempt.RecordConfirmation(confirmationId, actor, safeReason, now);
        Touch(now);
    }

    public void ResumeVerifiedRefund(int sequence, DateTimeOffset now)
    {
        if (!IsCurrentRefund(sequence) || RefundCheckLease is null)
            throw OrderException.InvalidRefundCheck();

        RefundReviewReason = null;
        RefundCheckStatus = RefundCheckStatus.Waiting;
        Touch(now);
    }

    public void AwaitRefundEvent(int sequence, DateTimeOffset now)
    {
        if (!IsCurrentRefund(sequence) || RefundCheckStatus != RefundCheckStatus.Waiting)
            return;

        UpdateCheck(RefundCheckStatus.AwaitingEvent, now);
    }

    public void ConfirmProcessedRefund(int sequence, DateTimeOffset now)
    {
        if (Status == OrderStatus.Reversed && ReversalReason == Orders.ReversalReason.Refund
            && RefundCheckStatus == RefundCheckStatus.Review
            && IsCurrentRefund(sequence)
            && (RefundReviewReason == Orders.RefundReviewReason.AmbiguousAttempt
                || _manualRefundAttempts.Any(item => item.Sequence == sequence && item.ConfirmationId is not null)))
        {
            RefundReviewReason = null;
            CompleteRefund(ManualRefundOutcome.Confirmed, now);
        }
    }

    public void ReviewRefund(RefundReviewReason reason, DateTimeOffset now)
    {
        if (RefundCheckStatus is RefundCheckStatus.None or RefundCheckStatus.Review)
            return;

        var lease = RefundCheckLease;
        var until = RefundLeaseUntil;
        RefundReviewReason = reason;
        UpdateCheck(RefundCheckStatus.Review, now);
        RefundCheckLease = lease;
        RefundLeaseUntil = until;
    }

    public int RecordManualRefund(AccountId actorId, ManualRefundReason reason, DateTimeOffset now)
    {
        if (actorId == default || reason is null || RefundRequestedAt is null)
            throw OrderException.ReasonRequired();

        var sequence = _manualRefundAttempts.Count + 1;
        _manualRefundAttempts.Add(ManualRefundAttempt.Request(Id, sequence, actorId, reason, now));

        return sequence;
    }

    public void ResolveManualRefund(
        int sequence,
        ManualRefundOutcome outcome,
        DateTimeOffset now,
        ProviderEventId? rejectionId = null
    )
    {
        if (!IsCurrentRefund(sequence) || RefundCheckStatus != RefundCheckStatus.Waiting)
            return;

        var attempt = _manualRefundAttempts.Single(item => item.Sequence == sequence);
        if (outcome == ManualRefundOutcome.Rejected)
        {
            if (rejectionId is { } proof)
                attempt.RecordRejection(proof);
            CompleteRefund(outcome, now);
            RefundRequestedAt = null;
        }
        else if (outcome == ManualRefundOutcome.Accepted && attempt.Outcome == ManualRefundOutcome.Unknown)
        {
            attempt.Resolve(outcome, now);
            Touch(now);
        }
    }

    private void CompleteRefund(ManualRefundOutcome outcome, DateTimeOffset now)
    {
        var attempt = _manualRefundAttempts.Single(item => item.Sequence == _manualRefundAttempts.Count);
        attempt.Resolve(outcome, now);
        UpdateCheck(RefundCheckStatus.None, now);
    }

    private void UpdateCheck(RefundCheckStatus status, DateTimeOffset now)
    {
        if (RefundCheckLease is not null)
            LastRefundCheckAt = now.ToStoredPrecision();
        RefundCheckStatus = status;
        RefundCheckLease = null;
        RefundLeaseUntil = null;
        NextRefundCheckAt = null;
        Touch(now);
    }

    private void Touch(DateTimeOffset now)
    {
        var changedAt = now.ToStoredPrecision();
        UpdatedAt = changedAt > UpdatedAt ? changedAt : UpdatedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
    }
}
