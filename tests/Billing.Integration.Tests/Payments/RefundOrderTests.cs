using Billing.Application;
using Billing.Application.Payments.RefundOrder;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Payments;

public sealed class RefundOrderTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    [Fact]
    public async Task RefundOrder_PaidOrder_ReversesTheOrder()
    {
        var order = await PaidOrderAsync();

        var result = await RefundAsync(order);

        Assert.IsType<Success<Unit>>(result.Value);
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task RefundOrder_PaidOrder_RecordsTheRequestTime()
    {
        var order = await PaidOrderAsync();

        await RefundAsync(order);

        Assert.Equal(Clock.GetUtcNow(), Assert.Single(await OrdersAsync()).RefundRequestedAt);
    }

    [Fact]
    public async Task RefundOrder_AlreadyReversedOrder_ReturnsFailedPrecondition()
    {
        var order = await PaidOrderAsync();
        await RefundAsync(order);

        var result = await RefundAsync(order);

        var failure = Assert.IsType<Failure.OrderReversed>(result.Value);
        Assert.IsType<FailureKind.Precondition>(failure.Kind);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task RefundOrder_DeclinedOrder_ReturnsNotPaid()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Declined(checkout));
        var order = Assert.Single(await OrdersAsync()).Id;

        var result = await RefundAsync(order);

        Assert.IsType<Failure.OrderNotPaid>(result.Value);
    }

    [Fact]
    public async Task RefundOrder_UnknownOrder_ReturnsNotFound()
    {
        var order = OrderId.New();

        var result = await RefundAsync(order);

        Assert.IsType<Failure.OrderNotFound>(result.Value);
    }

    private async Task<OrderId> PaidOrderAsync()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        var orders = await OrdersAsync();

        return orders.Single().Id;
    }

    private async Task<Result<Unit>> RefundAsync(OrderId order)
    {
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var result = await sender.Send(new RefundOrderCommand(order), TestContext.Current.CancellationToken);

        return result;
    }
}
