using Billing.Application.Providers;
using Billing.Domain;

namespace Billing.Application.Checkouts.CreateCheckout;

internal closed record ReservationResult
{
    public sealed record Hosted(CheckoutSession Session) : ReservationResult
    {
        public static Hosted Create(CheckoutSession session) =>
            new(session);
    }

    public sealed record Submit(IPaymentProvider Provider, ProviderCheckoutRequest Request) : ReservationResult
    {
        public static Submit Create(IPaymentProvider provider, ProviderCheckoutRequest request) =>
            new(provider, request);
    }

    public sealed record Resubmit(IPaymentProvider Provider, ProviderCheckoutRequest Request) : ReservationResult
    {
        public static Resubmit Create(IPaymentProvider provider, ProviderCheckoutRequest request) =>
            new(provider, request);
    }

    public sealed record Refused(Failure Failure) : ReservationResult
    {
        public static Refused Create(Failure failure) =>
            new(failure);
    }
}
