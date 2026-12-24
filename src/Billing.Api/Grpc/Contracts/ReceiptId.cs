using Google.Protobuf;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class ReceiptId
{
    private const int UuidLength = 16;

    public static ReceiptId From(DomainOrderId id) =>
        new() { Value = ByteString.CopyFrom(id.Value.ToByteArray(true)) };

    public static DomainOrderId ToDomain(ReceiptId? id) =>
        id is { Value.Length: UuidLength } && new Guid(id.Value.Span, true) is var value && value != Guid.Empty
            ? new DomainOrderId(value)
            : throw "receipt_id".ToInvalidArgument();
}
