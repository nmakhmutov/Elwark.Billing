using Billing.Application.Checkouts;
using Billing.Application.Checkouts.ActOnFakeCheckout;
using Billing.Application.Orders;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.PaymentProviders;
using NSubstitute;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Tests.Checkouts;

public sealed class ActOnFakeCheckoutCommandHandlerTests
{
    private static readonly CheckoutId Id = new(Guid.CreateVersion7());
    private static readonly ReturnUrl Return = new("https://folio.example.test/done");

    private readonly PaymentScenario _scenario = new();
    private readonly ICheckoutReader _checkouts = Substitute.For<ICheckoutReader>();
    private readonly IOrderReader _orders = Substitute.For<IOrderReader>();
    private readonly IPaymentSimulator _simulator = Substitute.For<IPaymentSimulator>();

    public ActOnFakeCheckoutCommandHandlerTests()
    {
        _simulator.Id.Returns(PaymentProvider.Fake);
        _simulator.Pay(Id, Arg.Any<ProviderItem>(), PaymentScenario.Price)
            .Returns(PaymentNotification.Paid.Create(
                new ProviderEventId("paid-1"),
                new ProviderOrderId(PaymentScenario.ProviderOrder),
                PaymentScenario.Price,
                Id,
                new ProviderItem(PaymentScenario.Item)
            ));
    }

    [Fact]
    public async Task Handle_PayOnAnOpenCheckout_StoresTheEventAndReturnsTheReturnUrl()
    {
        Stored(CheckoutStatus.Pending);

        var result = await ActAsync(FakeCheckoutOperation.Pay);

        Assert.Equal(Return, result.Value());
        _scenario.Events.Received(1)
            .Add(Arg.Any<EventId>(), PaymentProvider.Fake, Arg.Any<PaymentNotification>(), Arg.Any<DateTimeOffset>());
    }

    [Fact]
    public async Task Handle_RefundBeforePay_IsRefused()
    {
        Stored(CheckoutStatus.Pending);

        var result = await ActAsync(FakeCheckoutOperation.Refund);

        Assert.IsType<Failure.CheckoutActionRefused>(result.Failure());
    }

    [Fact]
    public async Task Handle_RefundOfAReversedCheckout_IsRefused()
    {
        Stored(CheckoutStatus.Completed);
        _orders.IsReversedAsync(Id, Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await ActAsync(FakeCheckoutOperation.Refund);

        Assert.IsType<Failure.CheckoutActionRefused>(result.Failure());
    }

    [Fact]
    public async Task Handle_PayOnAReversedCheckout_IsRefused()
    {
        Stored(CheckoutStatus.Pending);
        _orders.IsReversedAsync(Id, Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await ActAsync(FakeCheckoutOperation.Pay);

        Assert.IsType<Failure.CheckoutActionRefused>(result.Failure());
    }

    [Fact]
    public async Task Handle_UnknownCheckout_ReturnsNotFound()
    {
        var result = await ActAsync(FakeCheckoutOperation.Pay);

        Assert.IsType<Failure.CheckoutNotFound>(result.Failure());
    }

    private void Stored(CheckoutStatus status) =>
        _checkouts.FindByProviderAsync(PaymentProvider.Fake, Id, Arg.Any<CancellationToken>())
            .Returns(new StoredCheckout(
                new SkuId("sku"),
                PaymentScenario.Price,
                status,
                new HostedUrl("https://pay.example.test/session"),
                _scenario.Clock.GetUtcNow() + Checkout.Window,
                new ProviderItem(PaymentScenario.Item),
                Return,
                null,
                null
            ));

    private async Task<Result<ReturnUrl>> ActAsync(FakeCheckoutOperation operation)
    {
        var handler = new ActOnFakeCheckoutCommandHandler(
            _checkouts,
            _orders,
            [_simulator],
            _scenario.Processor,
            _scenario.Clock
        );
        var command = new ActOnFakeCheckoutCommand(Id, operation);

        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
