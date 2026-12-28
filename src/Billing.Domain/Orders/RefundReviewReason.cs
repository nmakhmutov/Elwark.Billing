namespace Billing.Domain.Orders;

public enum RefundReviewReason
{
    PaymentMismatch = 1,
    AmountMismatch = 2,
    ConflictingReversal = 3,
    EventConflict = 4,
    AmbiguousAttempt = 5
}
