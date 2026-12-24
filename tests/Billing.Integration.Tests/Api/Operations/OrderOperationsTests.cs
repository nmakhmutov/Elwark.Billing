using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using DomainOrderId = Billing.Domain.OrderId;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class OrderOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private static readonly Guid First = new("01990000-0000-7000-8000-000000000001");
    private static readonly Guid Second = new("01990000-0000-7000-8000-000000000002");
    private static readonly Guid Third = new("01990000-0000-7000-8000-000000000003");

    [Fact]
    public async Task ListOrders_BillingViewer_ReturnsOrders()
    {
        await Postgres.SeedPurchaseAsync(First, Account, TestTime.Now);
        await Postgres.SeedPurchaseAsync(Second, Account, TestTime.Now);

        var response = await Operations.ListOrdersAsync(new ListOrdersRequest(), Viewer);

        Assert.Equal([WireId(Second), WireId(First)], response.Orders.Select(order => order.OrderId));
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListOrders_NextPage_ReturnsFollowingOrders()
    {
        await Postgres.SeedPurchaseAsync(First, Account, TestTime.Now);
        await Postgres.SeedPurchaseAsync(Second, Account, TestTime.Now);
        await Postgres.SeedPurchaseAsync(Third, Account, TestTime.Now);
        var first = await Operations.ListOrdersAsync(Page(2), Viewer);

        var response = await Operations.ListOrdersAsync(Page(2, first.NextToken), Viewer);

        Assert.Equal([WireId(First)], response.Orders.Select(order => order.OrderId));
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListOrders_UnreadableToken_ReturnsInvalidArgument()
    {
        var call = async () => await Operations.ListOrdersAsync(Page(2, "not-a-token"), Viewer);

        var error = await Assert.ThrowsAsync<RpcException>(call);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task GetOrder_PaidOrder_ReturnsTheOrderSnapshot()
    {
        var order = await PaidOrderAsync();

        var response = await Operations.GetOrderAsync(new GetOrderRequest { OrderId = WireOrder(order) }, Viewer);

        Assert.Equal(Account, response.Order.AccountId.Value);
        Assert.Equal(Sku, response.Order.Sku.Value);
        Assert.Equal(CatalogSeeding.BasePrice, response.Order.AmountMinor);
        Assert.Equal("EUR", response.Order.Currency);
        Assert.Equal("paid", response.Order.Status);
        Assert.Equal(Fake, response.Order.ProviderId.Value);
        Assert.Equal(Item, response.Order.ProviderItem);
        Assert.Equal(ProviderOrder, response.Order.ProviderOrderId);
        Assert.Equal("seats", Assert.Single(response.Order.Attributes).Key);
    }

    [Fact]
    public async Task GetOrder_UnknownOrder_ReturnsNotFound()
    {
        var request = new GetOrderRequest { OrderId = WireId(First) };

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.GetOrderAsync(request, Viewer));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task GetOrder_MissingId_ReturnsInvalidArgument()
    {
        var request = new GetOrderRequest();

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.GetOrderAsync(request, Viewer));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task ListPaymentEvents_PaidAndRefundedOrder_ReturnsEventsInArrivalOrder()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        Clock.Advance(TimeSpan.FromSeconds(1));
        await DeliverAsync(Refunded(checkout));
        var order = Assert.Single(await OrdersAsync()).Id;

        var response = await Operations.ListPaymentEventsAsync(Events(order), Viewer);

        var stored = await EventsAsync();
        Assert.Equal(stored.Select(row => EventId.From(row.Id)), response.Events.Select(item => item.EventId));
        Assert.All(response.Events, item => Assert.Equal(WireOrder(order), item.OrderId));
        Assert.All(response.Events, item => Assert.Equal("processed", item.Status));
    }

    [Fact]
    public async Task ListPaymentEvents_SecondPage_ReturnsTheRemainingEvent()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        Clock.Advance(TimeSpan.FromSeconds(1));
        await DeliverAsync(Refunded(checkout));
        var order = Assert.Single(await OrdersAsync()).Id;
        var first = await Operations.ListPaymentEventsAsync(Events(order, 1), Viewer);

        var response = await Operations.ListPaymentEventsAsync(Events(order, 1, first.NextToken), Viewer);

        var stored = await EventAsync("refunded-1");
        Assert.Equal(EventId.From(stored.Id), Assert.Single(response.Events).EventId);
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListPaymentEvents_UnknownOrder_ReturnsNotFound()
    {
        var request = Events(new DomainOrderId(First));

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.ListPaymentEventsAsync(request, Viewer));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    private static Elwark.Contracts.Billing.V1.OrderId WireId(Guid id) =>
        WireOrder(new DomainOrderId(id));

    private static ListOrdersRequest Page(int limit, string? token = null)
    {
        var page = new PageRequest { Limit = limit };
        if (token is not null)
            page.Token = token;

        return new ListOrdersRequest { Page = page };
    }

    private static ListPaymentEventsRequest Events(DomainOrderId order, int limit = 10, string? token = null)
    {
        var page = new PageRequest { Limit = limit };
        if (token is not null)
            page.Token = token;

        return new ListPaymentEventsRequest { OrderId = WireOrder(order), Page = page };
    }
}
