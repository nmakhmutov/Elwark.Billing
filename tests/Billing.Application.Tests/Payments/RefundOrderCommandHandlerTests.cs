using Billing.Application.Payments.RefundOrder;
using Billing.Application.Providers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Extensions;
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
        _adapter.RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => ProviderRefundResult.Rejected.Create(
                new ProviderRefundObservation.Rejected(PaymentProvider.Fake, call.Arg<ProviderRefundRequest>())));

        var result = await RefundAsync();

        Assert.IsType<Failure.RefundRejected>(result.Failure());
        Assert.Null(_order.RefundRequestedAt);
    }

    [Fact]
    public async Task Handle_ConfirmationExpiresWhileLoading_DeniesWithoutProviderCall()
    {
        var now = _scenario.Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(5), true, true, true);
        _scenario.Orders.LoadForRefundAsync(_order.Id, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _scenario.Clock.Advance(TimeSpan.FromMinutes(2).Add(TimeSpan.FromTicks(1)));
                return Task.FromResult<Order?>(_order);
            });

        var result = await Handler().Handle(
            new RefundOrderCommand(_order.Id, "Manual refund approved", actor),
            TestContext.Current.CancellationToken);

        Assert.IsType<Failure.RefundOperatorDenied>(result.Failure());
        Assert.Empty(_order.ManualRefundAttempts);
        await _adapter.DidNotReceive()
            .RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>());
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
    public async Task Handle_LateRepeatWithUnknownOutcome_SendsNoSecondRequest()
    {
        Answer(new ProviderRefundResult.Uncertain());
        await RefundAsync();
        _scenario.Clock.Advance(TimeSpan.FromDays(1));

        var result = await RefundAsync();

        Assert.IsType<Failure.RefundPending>(result.Failure());
        await _adapter.Received(1)
            .RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>());
    }

    private void Answer(ProviderRefundResult result) =>
        _adapter.RefundAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(result);

    private RefundOrderCommandHandler Handler() =>
        new(
            _scenario.Orders,
            [_adapter],
            _scenario.Processor,
            _scenario.Evidence,
            _scenario.Events,
            _scenario.UnitOfWork,
            _scenario.Clock,
            NullLogger<RefundOrderCommandHandler>.Instance
        );

    private async Task<Result<Unit>> RefundAsync()
    {
        var now = _scenario.Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(5), true, true, true);
        var command = new RefundOrderCommand(_order.Id, "Manual refund approved", actor);

        var result = await Handler().Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
