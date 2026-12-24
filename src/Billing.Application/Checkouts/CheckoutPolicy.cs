using Billing.Domain;

namespace Billing.Application.Checkouts;

public sealed record CheckoutPolicy(bool AllowsLoopbackHttp)
{
    public bool Permits(WebAddress address) =>
        address.IsSecure || AllowsLoopbackHttp;
}
