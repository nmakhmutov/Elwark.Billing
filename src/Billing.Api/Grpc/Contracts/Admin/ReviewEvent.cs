using Billing.Application.Payments;
using Elwark.Contracts.Common.V1;
using Google.Protobuf.WellKnownTypes;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ReviewEvent
{
    internal static ReviewEvent From(ReviewEventDetails details)
    {
        var message = new ReviewEvent
        {
            EventId = details.Id is { } id ? Common.V1.EventId.From(id) : null,
            ProviderId = details.ProviderId is { } provider ? V1.ProviderId.From(provider) : null,
            Kind = ToWire(details.Kind),
            Reason = ToWire(details.Reason),
            CheckoutId = details.CheckoutId is { } checkout ? Billing.V1.CheckoutId.From(checkout) : null,
            OrderId = details.OrderId is { } order ? Billing.V1.OrderId.From(order) : null,
            ReceivedAt = details.ReceivedAt is { } received ? Timestamp.FromDateTimeOffset(received) : null,
            UpdatedAt = details.SetAsideAt is { } setAside ? Timestamp.FromDateTimeOffset(setAside) : null
        };
        if (details.ProviderOrderId is { } providerOrder)
            message.ProviderOrderId = providerOrder.Value;
        if (details.AmountMinor is { } amount)
            message.AmountMinor = amount;
        if (details.Currency is { } currency)
            message.Currency = currency.Value;

        return message;
    }

    internal static PaymentEventKind ToWire(ProviderEventKind kind) =>
        kind switch
        {
            ProviderEventKind.Paid => PaymentEventKind.Paid,
            ProviderEventKind.Declined => PaymentEventKind.Declined,
            ProviderEventKind.Refunded => PaymentEventKind.Refunded,
            ProviderEventKind.ChargedBack => PaymentEventKind.ChargedBack,
            _ => PaymentEventKind.Unspecified
        };

    internal static PaymentReviewReason ToWire(ReviewReason? reason) =>
        reason switch
        {
            ReviewReason.UnknownCheckout => PaymentReviewReason.UnknownCheckout,
            ReviewReason.StaleAttempt => PaymentReviewReason.StaleAttempt,
            ReviewReason.SecondPayment => PaymentReviewReason.SecondPayment,
            ReviewReason.QuoteMismatch => PaymentReviewReason.QuoteMismatch,
            ReviewReason.ProviderOrderConflict => PaymentReviewReason.ProviderOrderConflict,
            ReviewReason.PaymentNotReceived => PaymentReviewReason.PaymentNotReceived,
            ReviewReason.RetriesExhausted => PaymentReviewReason.RetriesExhausted,
            ReviewReason.Unreadable => PaymentReviewReason.Unreadable,
            _ => PaymentReviewReason.Unspecified
        };
}
