using Google.Protobuf;
using DomainCheckoutId = Billing.Domain.CheckoutId;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class CheckoutId
{
    private const int UuidLength = 16;

    public static CheckoutId From(DomainCheckoutId id) =>
        new() { Value = ByteString.CopyFrom(id.Value.ToByteArray(true)) };

    public static DomainCheckoutId ToDomain(CheckoutId? id) =>
        id is { Value.Length: UuidLength } && new Guid(id.Value.Span, true) is var value && value != Guid.Empty
            ? new DomainCheckoutId(value)
            : throw "checkout_id".ToInvalidArgument();
}
