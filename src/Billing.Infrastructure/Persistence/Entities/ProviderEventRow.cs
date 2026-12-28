using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Orders;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class ProviderEventRow
{
    private ProviderEventRow()
    {
    }

    public EventId Id { get; private set; }

    public ProviderId ProviderId { get; private set; }

    public ProviderEventId ProviderEventId { get; private set; }

    public ProviderEventKind Kind { get; private set; }

    public ProviderOrderId ProviderOrderId { get; private set; }

    public CheckoutId? CheckoutId { get; private set; }

    public int? RefundSequence { get; private set; }

    public void LinkRefund(int sequence) => RefundSequence = sequence;

    public ProviderItem? ProviderItem { get; private set; }

    public long AmountMinor { get; private set; }

    public Currency Currency { get; private set; }

    public ProviderEventStatus Status { get; private set; }

    public ReviewReason? ReviewReason { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public LeaseId? LeaseId { get; private set; }

    public static ProviderEventRow Conflict(
        EventId id,
        ProviderId provider,
        PaymentNotification notification,
        DateTimeOffset now
    )
    {
        var row = From(id, provider, notification, now);
        row.Status = ProviderEventStatus.Review;
        row.ReviewReason = Application.Payments.ReviewReason.ProviderOrderConflict;
        row.ProcessedAt = now;
        row.NextAttemptAt = null;

        return row;
    }

    public static ProviderEventRow From(
        EventId id,
        ProviderId provider,
        PaymentNotification notification,
        DateTimeOffset now
    )
    {
        var row = new ProviderEventRow
        {
            Id = id,
            ProviderId = provider,
            ProviderEventId = notification.EventId,
            ProviderOrderId = notification.OrderId,
            AmountMinor = notification.Amount.MinorUnits,
            Currency = notification.Amount.Currency,
            Status = ProviderEventStatus.Pending,
            ReceivedAt = now,
            NextAttemptAt = now
        };
        switch (notification)
        {
            case PaymentNotification.Paid paid:
                row.Kind = ProviderEventKind.Paid;
                row.CheckoutId = paid.CheckoutId;
                row.ProviderItem = paid.Item;
                break;
            case PaymentNotification.Declined declined:
                row.Kind = ProviderEventKind.Declined;
                row.CheckoutId = declined.CheckoutId;
                row.ProviderItem = declined.Item;
                break;
            case PaymentNotification.Reversed reversed:
                row.Kind = reversed.Reason == ReversalReason.Chargeback
                    ? ProviderEventKind.ChargedBack
                    : ProviderEventKind.Refunded;
                row.CheckoutId = reversed.CheckoutId;
                row.RefundSequence = reversed.RefundSequence;
                break;
        }

        return row;
    }

    public PaymentNotification ToNotification()
    {
        var amount = new Money(AmountMinor, Currency);
        PaymentNotification notification = Kind switch
        {
            ProviderEventKind.Paid => PaymentNotification.Paid.Create(
                ProviderEventId,
                ProviderOrderId,
                amount,
                CheckoutId!.Value,
                ProviderItem!.Value
            ),
            ProviderEventKind.Declined => PaymentNotification.Declined.Create(
                ProviderEventId,
                ProviderOrderId,
                amount,
                CheckoutId!.Value,
                ProviderItem
            ),
            ProviderEventKind.Refunded => Reversal(amount, ReversalReason.Refund),
            ProviderEventKind.ChargedBack => Reversal(amount, ReversalReason.Chargeback),
            _ => throw new InvalidOperationException("The stored provider event kind is unknown.")
        };

        return notification;
    }

    private PaymentNotification.Reversed Reversal(Money amount, ReversalReason reason) =>
        PaymentNotification.Reversed.Create(ProviderEventId, ProviderOrderId, amount, CheckoutId, reason, RefundSequence);
}
