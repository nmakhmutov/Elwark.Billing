using Billing.Application.AccountEvents.ReceiveAccountDeleted;
using Google.Protobuf.WellKnownTypes;

namespace Elwark.Contracts.Identity.Events.V1;

public sealed partial class AccountDeleted
{
    public ReceiveAccountDeletedCommand ToCommand()
    {
        if (EventId is not { Value.Length: 16 } eventId
            || (eventId.Value.Span[6] & 0xf0) != 0x70
            || (eventId.Value.Span[8] & 0xc0) != 0x80)
            throw "event_id".ToInvalidArgument();

        var occurredAt = ReadOccurredAt(OccurredAt);

        return new ReceiveAccountDeletedCommand(
            Elwark.Contracts.Common.V1.EventId.ToDomain(eventId),
            Elwark.Contracts.Common.V1.AccountId.ToDomain(AccountId),
            occurredAt
        );
    }

    private static DateTimeOffset ReadOccurredAt(Timestamp? timestamp)
    {
        if (timestamp is null)
            throw "occurred_at".ToInvalidArgument();

        try
        {
            var value = timestamp.ToDateTimeOffset();

            return value.AddTicks(-(value.Ticks % 10));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException)
        {
            throw "occurred_at".ToInvalidArgument();
        }
    }
}
