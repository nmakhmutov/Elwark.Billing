namespace Billing.Application.Payments;

public enum ReviewReason
{
    UnknownCheckout = 1,
    StaleAttempt = 2,
    SecondPayment = 3,
    QuoteMismatch = 4,
    ProviderOrderConflict = 5,
    PaymentNotReceived = 6,
    RetriesExhausted = 7,
    Unreadable = 8
}
