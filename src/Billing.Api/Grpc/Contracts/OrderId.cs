using Google.Protobuf;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class OrderId
{
    private const int UuidLength = 16;

    public static OrderId From(DomainOrderId id) =>
        new() { Value = ByteString.CopyFrom(id.Value.ToByteArray(true)) };

    public static DomainOrderId ToDomain(OrderId? id) =>
        id is { Value.Length: UuidLength } && new Guid(id.Value.Span, true) is var value && value != Guid.Empty
            ? new DomainOrderId(value)
            : throw "order_id".ToInvalidArgument();
}
