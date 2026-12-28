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
    public void DetachBuyer_PendingRefund_PreservesBuyerAndFinancialSnapshot()
    {
        _order.Pay(Now);
        _order.RequestRefund(Later);

        Assert.Throws<OrderException>(() => _order.DetachBuyer(Later));

        Assert.Equal(new AccountId(42), _order.AccountId);
        Assert.Equal(Price, _order.Price);
        Assert.Equal(Later, _order.RefundRequestedAt);
    }

    [Fact]
    public void DetachBuyer_SettledOrder_RepeatedUnlinkAndReversalDoNotEmitPurchaseEvents()
    {
        _order.Pay(Now);
        _order.DequeueEvents();
        _order.DetachBuyer(Later);
        _order.DetachBuyer(Later.AddHours(1));

        _order.Reverse(Price, ReversalReason.Chargeback, Later);

        Assert.Null(_order.AccountId);
        Assert.Equal(SkuAttributes.None, _order.Attributes);
        Assert.Equal(Now, _order.PurchasedAt);
        Assert.Equal(ReversalReason.Chargeback, _order.ReversalReason);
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

        Assert.IsType<OrderReversalResult.ConflictingReversal>(result);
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

    [Fact]
    public void DeferRefundCheck_ClockMovedBackwards_IncreasesStoredVersion()
    {
        _order.Pay(Now);
        _order.RequestRefund(Later);
        var version = _order.UpdatedAt;

        _order.DeferRefundCheck(Now);

        Assert.Equal(version.AddTicks(TimeSpan.TicksPerMicrosecond), _order.UpdatedAt);
        Assert.Equal(Later, _order.RefundRequestedAt);
        Assert.Equal(Later.AddMinutes(1), _order.NextRefundCheckAt);
    }

    [Fact]
    public void TryClaimRequestedCheck_ActiveLease_RejectsSecondClaimWithoutChange()
    {
        _order.Pay(Now);
        _order.RequestRefund(Now);
        ManualRefundReason.TryCreate("Approved", out var reason);
        var sequence = _order.RecordManualRefund(new AccountId(11), reason!, Now);
        var lease = new LeaseId(Guid.CreateVersion7());
        Assert.True(_order.TryClaimRequestedCheck(sequence, lease, Now, Later));
        var version = _order.UpdatedAt;

        var claimed = _order.TryClaimRequestedCheck(sequence, new LeaseId(Guid.CreateVersion7()), Now, Later);

        Assert.False(claimed);
        Assert.Equal(version, _order.UpdatedAt);
        Assert.True(_order.OwnsRefundCheck(sequence, lease, Now));
        Assert.False(_order.OwnsRefundCheck(sequence, lease, Later));
    }

    [Fact]
    public void RequestRefund_PaidOrder_ArmsFirstCheckBeforeProviderCall()
    {
        _order.Pay(Now);

        var result = _order.RequestRefund(Later);

        Assert.IsType<OrderRefundResult.Requested>(result);
        Assert.Equal(Later, _order.RefundRequestedAt);
        Assert.Equal(Later.AddMinutes(1), _order.NextRefundCheckAt);
    }

    [Fact]
    public void RequestRefund_PendingOrder_ReturnsNotPaid()
    {
        var result = _order.RequestRefund(Now);

        Assert.IsType<OrderRefundResult.NotPaid>(result);
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_ReversedOrder_ReturnsAlreadyReversed()
    {
        _order.Reverse(Price, ReversalReason.Refund, Now);

        var result = _order.RequestRefund(Later);

        Assert.IsType<OrderRefundResult.AlreadyReversed>(result);
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public void RequestRefund_LongOutstanding_KeepsOriginalRequest()
    {
        _order.Pay(Now);
        _order.RequestRefund(Now);

        var result = _order.RequestRefund(Now.AddDays(1));

        Assert.IsType<OrderRefundResult.Outstanding>(result);
        Assert.Equal(Now, _order.RefundRequestedAt);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 15)]
    [InlineData(15, 60)]
    [InlineData(60, 420)]
    [InlineData(420, 780)]
    [InlineData(1440, 1500)]
    public void DeferRefundCheck_AbsoluteSchedule_SkipsMissedIntervals(int elapsed, int expected)
    {
        _order.Pay(Now);
        _order.RequestRefund(Now);

        _order.DeferRefundCheck(Now.AddMinutes(elapsed));

        Assert.Equal(Now.AddMinutes(expected), _order.NextRefundCheckAt);
        Assert.Equal(Now, _order.RefundRequestedAt);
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
