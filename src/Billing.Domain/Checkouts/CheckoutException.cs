namespace Billing.Domain.Checkouts;

public sealed class CheckoutException : DomainException
{
    private CheckoutException(string code, string message)
        : base(code, message)
    {
    }

    public static CheckoutException IdentityRequired() =>
        new(nameof(IdentityRequired), "A checkout requires its identifiers.");

    public static CheckoutException QuoteRequired() =>
        new(nameof(QuoteRequired), "A checkout requires a price, a provider item and a return URL.");

    public static CheckoutException NotPending() =>
        new(nameof(NotPending), "The checkout does not await a hosted session.");

    public static CheckoutException AlreadyCompleted() =>
        new(nameof(AlreadyCompleted), "A completed checkout cannot be replaced.");

    public static CheckoutException PaymentRequired() =>
        new(nameof(PaymentRequired), "A payment requires the provider order it belongs to.");
}
