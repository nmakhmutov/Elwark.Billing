using Billing.Application;
using Billing.Application.Checkouts.GetCheckout;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class GetCheckoutRequest
{
    internal GetCheckoutQuery ToQuery(ProductClient caller) =>
        new(caller, Common.V1.AccountId.ToDomain(AccountId), V1.CheckoutId.ToDomain(CheckoutId));
}
