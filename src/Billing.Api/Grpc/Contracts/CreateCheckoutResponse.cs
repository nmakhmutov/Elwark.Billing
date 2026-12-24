using Billing.Application.Checkouts.CreateCheckout;
using Google.Protobuf.WellKnownTypes;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class CreateCheckoutResponse
{
    internal static CreateCheckoutResponse From(CheckoutSession session) =>
        new()
        {
            CheckoutId = CheckoutId.From(session.Id),
            Url = session.Url.Value,
            ExpiresAt = Timestamp.FromDateTimeOffset(session.ExpiresAt)
        };
}
