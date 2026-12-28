using Billing.Domain.Extensions;

namespace Billing.Domain.Orders;

public sealed class ManualRefundAttempt
{
    private ManualRefundAttempt()
    {
    }

    public OrderId OrderId { get; private set; }

    public int Sequence { get; private set; }

    public AccountId ActorId { get; private set; }

    public ManualRefundReason Reason { get; private set; } = null!;

    public DateTimeOffset RequestedAt { get; private set; }

    public ManualRefundOutcome Outcome { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public ProviderEventId? ConfirmationId { get; private set; }

    public ManualRefundReason? ConfirmationReason { get; private set; }

    public AccountId? ConfirmedBy { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    internal static ManualRefundAttempt Request(
        OrderId orderId,
        int sequence,
        AccountId actorId,
        ManualRefundReason reason,
        DateTimeOffset now
    ) =>
        new()
        {
            OrderId = orderId,
            Sequence = sequence,
            ActorId = actorId,
            Reason = reason,
            RequestedAt = now.ToStoredPrecision(),
            Outcome = ManualRefundOutcome.Unknown
        };

    internal void RemoveBuyerReference(AccountId buyer)
    {
        Reason = Reason.WithoutBuyer(buyer);
        ConfirmationReason = ConfirmationReason?.WithoutBuyer(buyer);
    }

    internal void RecordConfirmation(
        ProviderEventId id,
        AccountId actor,
        ManualRefundReason reason,
        DateTimeOffset now
    )
    {
        ConfirmationId = id;
        ConfirmationReason = reason;
        ConfirmedBy = actor;
        ConfirmedAt = now.ToStoredPrecision();
    }

    internal void RecordRejection(ProviderEventId id)
    {
        if (id.IsEmpty || ConfirmationId is { } previous && previous != id)
            throw OrderException.InvalidRefundCheck();

        ConfirmationId = id;
    }

    internal void Resolve(ManualRefundOutcome outcome, DateTimeOffset now)
    {
        if (outcome is not (ManualRefundOutcome.Accepted or ManualRefundOutcome.Rejected or ManualRefundOutcome.Confirmed))
            throw OrderException.ReasonRequired();

        Outcome = outcome;
        ResolvedAt = now.ToStoredPrecision();
    }
}
