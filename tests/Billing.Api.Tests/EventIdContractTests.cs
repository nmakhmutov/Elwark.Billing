using Elwark.Contracts;
using Elwark.Contracts.Billing.Admin.V1;
using Google.Protobuf;
using Grpc.Core;
using Xunit;
using DomainEventId = Billing.Domain.EventId;
using WireEventId = Elwark.Contracts.Common.V1.EventId;

namespace Billing.Api.Tests;

public sealed class EventIdContractTests
{
    [Fact]
    public void PaymentEvent_EventId_UsesCommonEventId()
    {
        var id = new DomainEventId(Guid.CreateVersion7());
        var message = new PaymentEvent { EventId = WireEventId.From(id) };

        var restored = PaymentEvent.Parser.ParseFrom(message.ToByteArray());

        Assert.Equal(id, restored.EventId.ToDomain());
    }

    [Fact]
    public void From_EventId_RoundTripsInNetworkByteOrder()
    {
        var id = new DomainEventId(Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"));

        var wire = WireEventId.From(id);

        Assert.Equal("00112233445566778899AABBCCDDEEFF", Convert.ToHexString(wire.Value.Span));
        Assert.Equal(id, wire.ToDomain());
    }

    [Theory, InlineData(0), InlineData(15), InlineData(17)]
    public void TryToDomain_InvalidLength_ReturnsNull(int length)
    {
        var wire = new WireEventId { Value = ByteString.CopyFrom(new byte[length]) };

        var value = wire.TryToDomain();

        Assert.Null(value);
        var error = Assert.Throws<InvalidWireValueException>(() => wire.ToDomain());
        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public void TryToDomain_EmptyGuid_ReturnsNull()
    {
        var wire = new WireEventId { Value = ByteString.CopyFrom(new byte[16]) };

        var value = wire.TryToDomain();

        Assert.Null(value);
        var error = Assert.Throws<InvalidWireValueException>(() => wire.ToDomain());
        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public void From_EmptyId_Throws()
    {
        Assert.Throws<ArgumentException>(() => WireEventId.From(default));
    }

    [Fact]
    public void ToDomain_MissingId_Throws()
    {
        var error = Assert.Throws<InvalidWireValueException>(() => WireEventId.ToDomain(null));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }
}
