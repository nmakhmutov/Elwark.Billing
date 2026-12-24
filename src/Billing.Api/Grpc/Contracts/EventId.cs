using Google.Protobuf;
using Grpc.Core;
using DomainEventId = Billing.Domain.EventId;

namespace Elwark.Contracts.Common.V1;

public sealed partial class EventId
{
    private const int UuidLength = 16;

    public static EventId From(DomainEventId id)
    {
        if (id.IsEmpty)
            throw new ArgumentException("Invalid event_id.", nameof(id));

        return new EventId { Value = ByteString.CopyFrom(id.Value.ToByteArray(true)) };
    }

    public static DomainEventId ToDomain(EventId? id) =>
        (id ?? new EventId()).ToDomain();

    public DomainEventId ToDomain() =>
        TryToDomain() ?? throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid event_id."));

    public DomainEventId? TryToDomain() =>
        Value.Length == UuidLength && new Guid(Value.Span, true) is var id && id != Guid.Empty
            ? new DomainEventId(id)
            : null;
}
