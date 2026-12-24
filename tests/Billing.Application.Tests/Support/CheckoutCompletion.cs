using Billing.Domain.Checkouts;

namespace Billing.Application.Tests.Support;

internal static class CheckoutCompletion
{
    extension(Checkout checkout)
    {
        internal void MarkCompleted() =>
            typeof(Checkout)
                .GetProperty(nameof(Checkout.Status))!
                .SetValue(checkout, CheckoutStatus.Completed);
    }
}
