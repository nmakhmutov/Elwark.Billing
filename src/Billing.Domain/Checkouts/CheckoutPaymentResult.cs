namespace Billing.Domain.Checkouts;

public closed record CheckoutPaymentResult
{
    public sealed record Completed : CheckoutPaymentResult;

    public sealed record Repeated : CheckoutPaymentResult;

    public sealed record Superseded : CheckoutPaymentResult;

    public sealed record AlreadyPaid : CheckoutPaymentResult;

    public sealed record Mismatch : CheckoutPaymentResult;
}
