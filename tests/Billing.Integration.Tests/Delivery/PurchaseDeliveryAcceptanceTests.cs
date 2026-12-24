using System.Net;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;
using WireReason = Elwark.Contracts.Billing.Events.V1.ReversalReason;

namespace Billing.Integration.Tests.Delivery;

public sealed class PurchaseDeliveryAcceptanceTests(PostgresFixture postgres) : DeliveryTest(postgres)
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task Deliver_PaidAndRefundedOnTheFakePage_ProductReceivesBothDespiteAnOutage()
    {
        var checkout = await OpenAsync();
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);
        using var paid = await ActAsync(checkout, "pay");
        var payment = Assert.Single(await EventsAsync());
        var replay = await DeliverAsync(Event("paid", checkout, payment.ProviderEventId.Value, "another-order"));
        var outage = await RunAsync();
        Folio.Answer = ProductServer.Acknowledge;
        Clock.Advance(FirstRetry);
        var completed = await RunAsync();
        using var refunded = await ActAsync(checkout, "refund");

        var reversed = await RunAsync();

        Assert.Equal(HttpStatusCode.Redirect, paid.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay);
        Assert.Equal(HttpStatusCode.Redirect, refunded.StatusCode);
        Assert.Single(await OrdersAsync());
        Assert.Equal((1, 1, 1), (outage.RetryScheduledCount, completed.DeliveredCount, reversed.DeliveredCount));
        Assert.Equal(
            [
                HandleBillingEventRequest.EventOneofCase.Completed,
                HandleBillingEventRequest.EventOneofCase.Completed,
                HandleBillingEventRequest.EventOneofCase.Reversed
            ],
            Folio.Received.Select(received => received.Request.EventCase)
        );
        Assert.Equal(Folio.Received[0].EventId, Folio.Received[1].EventId);
        Assert.Equal(
            Folio.Received[1].Request.Completed.OrderId,
            Folio.Received[2].Request.Reversed.OrderId
        );
        Assert.Equal(WireReason.Refund, Folio.Received[2].Request.Reversed.Reason);
        Assert.Empty(await RowsAsync());
    }
}
