using Billing.Domain.Orders;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Grpc.Core;
using DomainOrderId = Billing.Domain.OrderId;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class RefundOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    [Fact]
    public async Task RefundOrder_BillingAdmin_ProducesPurchaseReversed()
    {
        var order = await PaidOrderAsync();

        await Operations.RefundOrderAsync(Request(order), Admin);

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task RefundOrder_BillingViewer_ReturnsPermissionDenied()
    {
        var order = await PaidOrderAsync();

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.RefundOrderAsync(Request(order), Viewer));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Fact]
    public async Task RefundOrder_AlreadyReversedOrder_ReturnsFailedPrecondition()
    {
        var order = await PaidOrderAsync();
        await Operations.RefundOrderAsync(Request(order), Admin);

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.RefundOrderAsync(Request(order), Admin));

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
    }

    [Fact]
    public async Task RefundOrder_UnknownOrder_ReturnsNotFound()
    {
        var order = DomainOrderId.New();

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.RefundOrderAsync(Request(order), Admin));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task RefundOrder_PriceDeletedAfterPurchase_ReversesOrder()
    {
        var order = await PaidOrderAsync();
        var prices = await Operations.ListPricesAsync(new ListPricesRequest { ProviderItem = Item }, Admin);
        var price = Assert.Single(prices.Prices);
        await Operations.DeletePriceAsync(new DeletePriceRequest { PriceId = price.PriceId }, Admin);

        await Operations.RefundOrderAsync(Request(order), Admin);

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    private static RefundOrderRequest Request(DomainOrderId order) =>
        new() { OrderId = WireOrder(order) };
}
