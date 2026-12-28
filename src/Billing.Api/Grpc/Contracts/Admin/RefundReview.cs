using Billing.Application.Payments.RefundChecks;
using Billing.Domain.Orders;
using Google.Protobuf.WellKnownTypes;
using Check = Billing.Domain.Orders.RefundCheckStatus;
using Review = Billing.Domain.Orders.RefundReviewReason;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class RefundReview
{
    internal static RefundReview From(RefundReviewItem item)
    {
        var message = new RefundReview
        {
            Attempt = new RefundAttemptRef
            {
                OrderId = Billing.V1.OrderId.From(item.OrderId),
                Sequence = item.Sequence,
                UpdatedAt = Timestamp.FromDateTimeOffset(item.UpdatedAt)
            },
            ProviderId = V1.ProviderId.From(item.Provider),
            ProviderOrderId = item.Payment.Value,
            AmountMinor = item.Amount.MinorUnits,
            Currency = item.Amount.Currency.Value,
            RequestedAt = Timestamp.FromDateTimeOffset(item.RequestedAt),
            AttemptStatus = item.Outcome switch
            {
                ManualRefundOutcome.Unknown => RefundAttemptStatus.Unknown,
                ManualRefundOutcome.Accepted => RefundAttemptStatus.Accepted,
                _ => throw new InvalidOperationException()
            },
            CheckStatus = item.Status switch
            {
                Check.Waiting => RefundCheckStatus.Waiting,
                Check.AwaitingEvent => RefundCheckStatus.AwaitingEvent,
                Check.Review => RefundCheckStatus.Review,
                _ => throw new InvalidOperationException()
            },
            LastCheckAt = item.LastCheckAt is { } last ? Timestamp.FromDateTimeOffset(last) : null,
            NextCheckAt = item.NextCheckAt is { } next ? Timestamp.FromDateTimeOffset(next) : null
        };
        if (item.Reason is { } reason)
            message.ReviewReason = reason switch
            {
                Review.PaymentMismatch => RefundReviewReason.PaymentMismatch,
                Review.AmountMismatch => RefundReviewReason.AmountMismatch,
                Review.ConflictingReversal => RefundReviewReason.ConflictingReversal,
                Review.EventConflict => RefundReviewReason.EventConflict,
                Review.AmbiguousAttempt => RefundReviewReason.AmbiguousAttempt,
                _ => throw new InvalidOperationException()
            };

        return message;
    }
}
