using Billing.Domain.Checkouts;
using Billing.Domain.Orders;
using Billing.Domain.Orders.Events;

namespace Billing.Domain.Tests.Orders;

public sealed class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly Money Price = new(100, new Currency("EUR"));
    private static readonly Money OtherAmount = new(1, new Currency("EUR"));

    private readonly Order _order = Order.Open(
        new OrderId(Guid.CreateVersion7()),
        Checkout(),
        new ProviderOrderId("order-1"),
        Now
    );

    [Fact]
    public void Open_Checkout_IsPendingWithItsQuote()
    {
        var status = _order.Status;

        Assert.Equal(OrderStatus.Pending, status);
        Assert.Equal(Price, _order.Price);
        Assert.Empty(_order.DomainEvents);
    }

    [Fact]
    public void Open_WithoutProviderOrder_Throws()
    {
        var checkout = Checkout();

        var open = () => Order.Open(new OrderId(Guid.CreateVersion7()), checkout, default, Now);

        Assert.Throws<OrderException>(open);
    }

    [Fact]
    public void Pay_PendingOrder_RecordsThePurchase()
    {
        var result = _order.Pay(Now);

        Assert.IsType<OrderPaymentResult.Paid>(result);
        Assert.Equal(Now, _order.PurchasedAt);
        Assert.IsType<OrderEvent.PurchaseCompleted>(Assert.Single(_order.DomainEvents));
    }

    [Fact]
    public void Pay_DeclinedOrder_RecordsThePurchase()
    {
        _order.Decline(Now);

        var result = _order.Pay(Later);

        Assert.IsType<OrderPaymentResult.Paid>(result);
        Assert.Equal(OrderStatus.Paid, _order.Status);
    }

    [Fact]
    public void Pay_PaidOrder_ChangesNothing()
    {
        _order.Pay(Now);

        var result = _order.Pay(Later);

        Assert.IsType<OrderPaymentResult.AlreadyPaid>(result);
        Assert.Equal(Now, _order.UpdatedAt);
        Assert.Single(_order.DomainEvents);
    }

    [Fact]
    public void Pay_ReversedOrder_ChangesNothing()
    {
        _order.Reverse(Price, ReversalReason.Refund, Now);

        var result = _order.Pay(Later);

        Assert.IsType<OrderPaymentResult.AlreadyReversed>(result);
        Assert.Equal(OrderStatus.Reversed, _order.Status);
        Assert.Empty(_order.DomainEvents);
    }

    [Fact]
    public void Decline_PendingOrder_IsDeclined()
    {
        var result = _order.Decline(Later);

        Assert.IsType<OrderDeclineResult.Declined>(result);
        Assert.Equal(OrderStatus.Declined, _order.Status);
        Assert.Equal(Later, _order.UpdatedAt);
    }

    [Fact]
    public void Decline_DeclinedOrder_ChangesNothing()
    {
        _order.Decline(Now);

        var result = _order.Decline(Later);

        Assert.IsType<OrderDeclineResult.AlreadyDeclined>(result);
        Assert.Equal(Now, _order.UpdatedAt);
    }

    [Fact]
    public void Decline_PaidOrder_ChangesNothing()
    {
        _order.Pay(Now);

        var result = _order.Decline(Later);

        Assert.IsType<OrderDeclineResult.AlreadyPaid>(result);
        Assert.Equal(OrderStatus.Paid, _order.Status);
    }

    [Fact]
    public void Decline_ReversedOrder_ChangesNothing()
    {
        _order.Reverse(Price, ReversalReason.Refund, Now);

        var result = _order.Decline(Later);

        Assert.IsType<OrderDeclineResult.AlreadyReversed>(result);
        Assert.Equal(OrderStatus.Reversed, _order.Status);
    }

    [Theory]
    [InlineData(ReversalReason.Refund)]
    [InlineData(ReversalReason.Chargeback)]
    public void Reverse_PaidOrder_RecordsTheReversal(ReversalReason reason)
    {
        _order.Pay(Now);
        _order.DequeueEvents();

        var result = _order.Reverse(Price, reason, Later);

        Assert.IsType<OrderReversalResult.Applied>(result);
        Assert.Equal(reason, _order.ReversalReason);
        Assert.Equal(Later, _order.ReversedAt);
        Assert.IsType<OrderEvent.PurchaseReversed>(Assert.Single(_order.DomainEvents));
    }

    [Fact]
    public void Reverse_PendingOrder_RaisesNothing()
    {
        var result = _order.Reverse(Price, ReversalReason.Refund, Now);

        Assert.IsType<OrderReversalResult.Applied>(result);
        Assert.Equal(OrderStatus.Reversed, _order.Status);
        Assert.Empty(_order.DomainEvents);
    }

    [Fact]
    public void Reverse_ReversedOrder_ChangesNothing()
    {
        _order.Reverse(Price, ReversalReason.Refund, Now);

        var result = _order.Reverse(Price, ReversalReason.Chargeback, Later);

        Assert.IsType<OrderReversalResult.AlreadyReversed>(result);
        Assert.Equal(ReversalReason.Refund, _order.ReversalReason);
        Assert.Equal(Now, _order.UpdatedAt);
    }

    [Fact]
    public void Reverse_AnotherAmount_ChangesNothing()
    {
        _order.Pay(Now);

        var result = _order.Reverse(OtherAmount, ReversalReason.Refund, Later);

        Assert.IsType<OrderReversalResult.AmountMismatch>(result);
        Assert.Equal(OrderStatus.Paid, _order.Status);
        Assert.Null(_order.ReversedAt);
    }

    [Fact]
    public void Reverse_UnspecifiedReason_Throws()
    {
        var reverse = () => _order.Reverse(Price, ReversalReason.Unspecified, Now);

        Assert.Throws<OrderException>(reverse);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RequestRefund_PaidOrder_RecordsTheTime(bool repeatable)
    {
        _order.Pay(Now);

        var result = _order.RequestRefund(repeatable, Later);

        Assert.IsType<OrderRefundResult.Requested>(result);
        Assert.Equal(Later, _order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_PendingOrder_ReturnsNotPaid()
    {
        var result = _order.RequestRefund(true, Now);

        Assert.IsType<OrderRefundResult.NotPaid>(result);
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_ReversedOrder_ReturnsAlreadyReversed()
    {
        _order.Reverse(Price, ReversalReason.Refund, Now);

        var result = _order.RequestRefund(true, Later);

        Assert.IsType<OrderRefundResult.AlreadyReversed>(result);
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_LongOutstandingAndNotRepeatable_ReturnsOutstanding()
    {
        _order.Pay(Now);
        _order.RequestRefund(false, Now);

        var result = _order.RequestRefund(false, Now + Order.RefundRepeatDelay);

        Assert.IsType<OrderRefundResult.Outstanding>(result);
        Assert.Equal(Now, _order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_RepeatableWithinTheDelay_ReturnsOutstanding()
    {
        _order.Pay(Now);
        _order.RequestRefund(true, Now);

        var result = _order.RequestRefund(true, Now + Order.RefundRepeatDelay - TimeSpan.FromSeconds(1));

        Assert.IsType<OrderRefundResult.Outstanding>(result);
        Assert.Equal(Now, _order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_RepeatableAfterTheDelay_RecordsTheNewTime()
    {
        _order.Pay(Now);
        _order.RequestRefund(true, Now);

        var result = _order.RequestRefund(true, Now + Order.RefundRepeatDelay);

        Assert.IsType<OrderRefundResult.Requested>(result);
        Assert.Equal(Now + Order.RefundRepeatDelay, _order.RefundRequestedAt);
    }

    [Fact]
    public void WithdrawRefund_Requested_ClearsTheTime()
    {
        _order.Pay(Now);
        _order.RequestRefund(false, Now);

        var result = _order.WithdrawRefund(Later);

        Assert.IsType<OrderRefundWithdrawalResult.Withdrawn>(result);
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public void WithdrawRefund_NothingRequested_ChangesNothing()
    {
        _order.Pay(Now);

        var result = _order.WithdrawRefund(Later);

        Assert.IsType<OrderRefundWithdrawalResult.NotRequested>(result);
        Assert.Equal(Now, _order.UpdatedAt);
    }

    private static Checkout Checkout() =>
        Domain.Checkouts.Checkout.Reserve(
            new CheckoutId(Guid.CreateVersion7()),
            new CheckoutRequest(
                new ProductId("folio"),
                new AccountId(42),
                new IdempotencyKey("key"),
                new SkuId("sku"),
                null,
                new ReturnUrl("https://folio.example.test/done")
            ),
            new CheckoutQuote(
                new PriceId(Guid.CreateVersion7()),
                Price,
                SkuAttributes.None,
                new ProviderId("fake"),
                new ProviderItem("item")
            ),
            Now + Domain.Checkouts.Checkout.Window,
            Now
        );
}
