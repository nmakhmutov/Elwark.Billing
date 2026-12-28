using System.Net;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Common.V1;
using Elwark.Contracts.Identity.Events.V1;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.AccountEvents;

public sealed class AccountEventsTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Deliver_RepeatWithFractionalTimestamp_AcknowledgesOnce()
    {
        await using var host = await StartAsync();
        var request = Deleted();
        request.Deleted.OccurredAt.Nanos = 123456789;
        var first = await host.AccountEvents.DeliverAccountEventAsync(request, host.Call(TestTokens.AccountEvents()));

        var second = await host.AccountEvents.DeliverAccountEventAsync(request, host.Call(TestTokens.AccountEvents()));

        Assert.Equal(DeliveryAckOutcome.Applied, first.Outcome);
        Assert.Equal(DeliveryAckOutcome.AlreadyApplied, second.Outcome);
        Assert.Equal(request.Deleted.EventId, second.EventId);
    }

    [Fact]
    public async Task Deliver_ConflictingEventId_ReturnsAborted()
    {
        await using var host = await StartAsync();
        var request = Deleted();
        await host.AccountEvents.DeliverAccountEventAsync(request, host.Call(TestTokens.AccountEvents()));
        request.Deleted.AccountId.Value = 43;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.AccountEvents
            .DeliverAccountEventAsync(request, host.Call(TestTokens.AccountEvents())).ResponseAsync);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
    }

    [Fact]
    public async Task Deliver_WrongIssuer_IsUnauthenticated()
    {
        await using var host = await StartAsync();
        var token = TestTokens.AccountEvents();
        token.Issuer = "https://other.example.test";

        var error = await Assert.ThrowsAsync<RpcException>(() => host.AccountEvents
            .DeliverAccountEventAsync(Deleted(), host.Call(token)).ResponseAsync);

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Deliver_ReceiptAudience_IsDenied()
    {
        await using var host = await StartAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => host.AccountEvents
            .DeliverAccountEventAsync(Deleted(), host.Call(TestTokens.Machine())).ResponseAsync);

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Deliver_ForeignEvent_IsRejected()
    {
        await using var host = await StartAsync();
        var request = new DeliverAccountEventRequest { Enabled = new AccountEnabled() };

        var error = await Assert.ThrowsAsync<RpcException>(() => host.AccountEvents
            .DeliverAccountEventAsync(request, host.Call(TestTokens.AccountEvents())).ResponseAsync);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task Deliver_PublicPort_ReturnsNotFound()
    {
        await using var host = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post,
            "/elwark.identity.events.v1.AccountEventsReceiverService/DeliverAccountEvent");
        request.Content = new ByteArrayContent([]);
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/grpc");

        using var response = await host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<ApiHost> StartAsync() => ApiHost.StartAsync(new Dictionary<string, string?>
    {
        ["ConnectionStrings:PostgreSQL"] = Postgres.ConnectionString
    });

    private static DeliverAccountEventRequest Deleted() => new()
    {
        Deleted = new AccountDeleted
        {
            EventId = new EventId { Value = ByteString.CopyFrom(Guid.CreateVersion7().ToByteArray(true)) },
            AccountId = new AccountId { Value = 42 },
            OccurredAt = new Timestamp { Seconds = 1 }
        }
    };
}
