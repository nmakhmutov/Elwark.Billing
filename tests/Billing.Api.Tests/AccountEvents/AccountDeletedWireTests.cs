using Elwark.Contracts.Identity.Events.V1;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using WireAccountId = Elwark.Contracts.Common.V1.AccountId;
using WireEventId = Elwark.Contracts.Common.V1.EventId;

namespace Billing.Api.Tests.AccountEvents;

public sealed class AccountDeletedWireTests
{
    [Fact]
    public void ToCommand_ValidFractionalTime_NormalizesToMicroseconds()
    {
        var deleted = Create();
        deleted.OccurredAt.Nanos = 123456789;

        var command = deleted.ToCommand();

        Assert.Equal(1234560, command.OccurredAt.Ticks % TimeSpan.TicksPerSecond);
    }

    [Fact]
    public void ToCommand_InvalidTimestamp_ReportsOccurredAt()
    {
        var deleted = Create();
        deleted.OccurredAt.Nanos = -1;

        var error = Assert.Throws<Elwark.Contracts.InvalidWireValueException>(() => deleted.ToCommand());

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Contains("occurred_at", error.Status.Detail);
    }

    [Fact]
    public void ToCommand_NonVersionSevenId_Rejects()
    {
        var deleted = Create();
        deleted.EventId = new WireEventId { Value = ByteString.CopyFrom(Guid.NewGuid().ToByteArray(true)) };

        var error = Assert.Throws<Elwark.Contracts.InvalidWireValueException>(() => deleted.ToCommand());

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    private static AccountDeleted Create() => new()
    {
        EventId = new WireEventId { Value = ByteString.CopyFrom(Guid.CreateVersion7().ToByteArray(true)) },
        AccountId = new WireAccountId { Value = 42 },
        OccurredAt = new Timestamp { Seconds = 1 }
    };
}
