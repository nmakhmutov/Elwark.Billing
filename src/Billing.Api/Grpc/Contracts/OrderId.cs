using Google.Protobuf;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class OrderId
{
    public static OrderId From(DomainOrderId id) =>
        new() { Value = ByteString.CopyFrom(id.Value.ToByteArray(true)) };
}
