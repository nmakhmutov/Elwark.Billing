using System.Net;
using Billing.Application.Payments;
using Billing.Domain.Orders;
using Billing.Integration.Tests.Support;
using Grpc.Core;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using DomainStatus = Billing.Domain.Checkouts.CheckoutStatus;

namespace Billing.Integration.Tests.Payments;

public sealed class PaymentRaceTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    [Fact]
    public async Task Process_PaymentAheadOfReversal_CompletesThenReverses()
    {
        var checkout = await OpenAsync();
        await using var blocker = await HoldOrderAsync();
        var payment = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);
        var reversal = DeliverAsync(Refunded(checkout));
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        var statuses = await Task.WhenAll(payment, reversal);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], statuses);
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_ReversalAheadOfPayment_EndsReversedWithoutCompletion()
    {
        var checkout = await OpenAsync();
        await using var blocker = await HoldOrderAsync();
        var reversal = DeliverAsync(Refunded(checkout));
        await Postgres.WaitUntilBlockedAsync(1);
        var payment = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        var statuses = await Task.WhenAll(reversal, payment);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], statuses);
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Process_PaymentAheadOfSupersede_KeepsTheCheckoutCompleted()
    {
        var checkout = await OpenAsync();
        Clock.Advance(DomainCheckout.Window);
        await using var blocker = await HoldCheckoutsAsync();
        var payment = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);
        var supersede = OpenAsync();
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        await payment;

        var error = await Assert.ThrowsAsync<RpcException>(() => supersede);
        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal(DomainStatus.Completed, Assert.Single(await Postgres.ReadCheckoutsAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_SupersedeAheadOfPayment_SetsThePaymentAside()
    {
        var checkout = await OpenAsync();
        Clock.Advance(DomainCheckout.Window);
        await using var blocker = await HoldCheckoutsAsync();
        var supersede = OpenAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        var payment = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        await Task.WhenAll(supersede, payment);

        Assert.Equal(ReviewReason.StaleAttempt, Assert.Single(await EventsAsync()).ReviewReason);
        Assert.Empty(await OrdersAsync());
    }

    [Fact]
    public async Task Process_TwoPaymentsForOneCheckout_FulfilsOnlyOne()
    {
        var checkout = await OpenAsync();
        await using var blocker = await HoldCheckoutsAsync();
        var first = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);
        var second = DeliverAsync(Event("paid", checkout, "paid-2", "order-2"));
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        await Task.WhenAll(first, second);

        Assert.Single(await OrdersAsync());
        Assert.Equal(["purchase_completed"], await OutboxAsync());
        Assert.Equal(ReviewReason.SecondPayment, (await EventAsync("paid-2")).ReviewReason);
    }
}
