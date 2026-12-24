namespace Billing.Application.Checkouts.CreateCheckout;

internal closed record CheckoutStep
{
    public sealed record Finished(Result<CheckoutSession> Result) : CheckoutStep
    {
        public static Finished Create(Result<CheckoutSession> result) =>
            new(result);
    }

    public sealed record NextProvider : CheckoutStep;
}
