using Billing.Domain.Checkouts;
using Google.Protobuf.WellKnownTypes;
using DomainCheckoutStatus = Billing.Domain.Checkouts.CheckoutStatus;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class GetCheckoutResponse
{
    internal static GetCheckoutResponse From(CheckoutState state)
    {
        var response = new GetCheckoutResponse
        {
            Status = state.Status switch
            {
                DomainCheckoutStatus.Pending => CheckoutStatus.Pending,
                DomainCheckoutStatus.Completed => CheckoutStatus.Completed,
                DomainCheckoutStatus.Expired => CheckoutStatus.Expired,
                DomainCheckoutStatus.Failed => CheckoutStatus.Failed,
                _ => CheckoutStatus.Unspecified
            },
            ExpiresAt = Timestamp.FromDateTimeOffset(state.ExpiresAt)
        };
        if (state.Url is { } url)
            response.Url = url.Value;

        return response;
    }
}
