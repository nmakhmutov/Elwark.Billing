using Billing.Application.Payments.RefundOrder;
using Billing.Application.Providers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Mediator;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Billing.Application.Tests.Payments;

public sealed class RefundOrderCommandHandlerTests
{
    private readonly PaymentScenario _scenario = new();
    private readonly IPaymentRefunds _adapter = Substitute.For<IPaymentRefunds>();
    private readonly Order _order;

    public RefundOrderCommandHandlerTests()
    {
        _adapter.Id.Returns(PaymentProvider.Fake);
        Answer(ProviderRefundResult.Accepted.Create(null));
        _order = _scenario.PaidOrder();
    }

    [Fact]
    public async Task Handle_ProviderRejects_WithdrawsTheRequest()
    {
        Answer(new ProviderRefundResult.Rejected());

        var result = await RefundAsync();

        Assert.IsType<Failure.RefundRejected>(result.Failure());
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public async Task Handle_ProviderTimesOut_KeepsTheRequestOutstanding()
    {
        _adapter.RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<ProviderRefundResult>().Task);
        var pending = RefundAsync();

        _scenario.Clock.Advance(RefundOrderCommandHandler.ProviderTimeout);
        var result = await pending;

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.NotNull(_order.RefundRequestedAt);
    }

    [Fact]
    public async Task Handle_AcceptedWithoutEvent_SucceedsAndKeepsTheRequestOutstanding()
    {
        var result = await RefundAsync();

        Assert.Equal(Unit.Value, result.Value());
        Assert.Equal(_scenario.Clock.GetUtcNow(), _order.RefundRequestedAt);
        Assert.Equal(OrderStatus.Paid, _order.Status);
    }

    [Fact]
    public async Task Handle_MissingProvider_ReturnsUnavailableWithoutARequest()
    {
        _adapter.Id.Returns(new ProviderId("other"));

        var result = await RefundAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public async Task Handle_CallWhileTheProviderIsAnswering_SendsNoSecondRequest()
    {
        var answer = new TaskCompletionSource<ProviderRefundResult>();
        _adapter.IsRefundIdempotent.Returns(true);
        _adapter.RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(answer.Task, Task.FromResult<ProviderRefundResult>(ProviderRefundResult.Accepted.Create(null)));
        var first = RefundAsync();

        var second = await RefundAsync();
        answer.SetResult(ProviderRefundResult.Accepted.Create(null));
        await first;

        Assert.IsType<Failure.RefundPending>(second.Failure());
        await _adapter.Received(1)
            .RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_LateRepeatWithoutIdempotentRefunds_SendsNoSecondRequest()
    {
        Answer(new ProviderRefundResult.Uncertain());
        await RefundAsync();
        _scenario.Clock.Advance(Order.RefundRepeatDelay);

        var result = await RefundAsync();

        Assert.IsType<Failure.RefundPending>(result.Failure());
        await _adapter.Received(1)
            .RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_LateRepeatWithIdempotentRefunds_SendsTheRequestAgain()
    {
        _adapter.IsRefundIdempotent.Returns(true);
        Answer(new ProviderRefundResult.Uncertain());
        await RefundAsync();
        _scenario.Clock.Advance(Order.RefundRepeatDelay);

        await RefundAsync();

        await _adapter.Received(2)
            .RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_UnknownOrder_ReturnsNotFound()
    {
        var command = new RefundOrderCommand(OrderId.New());

        var result = await Handler().Handle(command, TestContext.Current.CancellationToken);

        Assert.IsType<Failure.OrderNotFound>(result.Failure());
    }

    private void Answer(ProviderRefundResult result) =>
        _adapter.RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(result);

    private RefundOrderCommandHandler Handler() =>
        new(
            _scenario.Orders,
            [_adapter],
            _scenario.Processor,
            _scenario.UnitOfWork,
            _scenario.Clock,
            NullLogger<RefundOrderCommandHandler>.Instance
        );

    private async Task<Result<Unit>> RefundAsync()
    {
        var command = new RefundOrderCommand(_order.Id);

        var result = await Handler().Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
