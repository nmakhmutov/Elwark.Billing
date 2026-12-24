using Google.Protobuf;
using DomainPriceId = Billing.Domain.PriceId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class PriceId
{
    private const int UuidLength = 16;

    public static PriceId From(DomainPriceId id) =>
        new() { Value = ByteString.CopyFrom(id.Value.ToByteArray(true)) };

    public static DomainPriceId ToDomain(PriceId? id) =>
        id is { Value.Length: UuidLength } && new Guid(id.Value.Span, true) is var value && value != Guid.Empty
            ? new DomainPriceId(value)
            : throw "price_id".ToInvalidArgument();
}
