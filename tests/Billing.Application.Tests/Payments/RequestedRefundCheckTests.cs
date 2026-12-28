using Billing.Application.Payments;
using Billing.Application.Payments.ConfirmRefundResult;
using Billing.Application.Payments.RefundChecks;
using Billing.Application.Payments.RequestRefundCheck;
using Billing.Application.Providers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Mediator;
using NSubstitute;

namespace Billing.Application.Tests.Payments;

public sealed class RequestedRefundCheckTests
{
    private readonly PaymentScenario _scenario = new();
    private readonly IPaymentRefundStatus _provider = Substitute.For<IPaymentRefundStatus>();
    private readonly RequestedRefundCheck _checks;
    private readonly RefundAttemptReference _attempt;
    private readonly Order _order;
    private readonly WriteOperator _actor;

    public RequestedRefundCheckTests()
    {
        var now = _scenario.Clock.UtcNow;
        _actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(5), true, true, true);
        _order = _scenario.PaidOrder();
        _order.RequestRefund(now);
        ManualRefundReason.TryCreate("Approved", out var reason);
        var sequence = _order.RecordManualRefund(_actor.ActorId, reason!, now);
        _attempt = new RefundAttemptReference(_order.Id, sequence, _order.UpdatedAt);
        _provider.Id.Returns(PaymentProvider.Fake);
        _provider.MinimumInterval.Returns(TimeSpan.FromSeconds(1));
        _scenario.Checks.ReserveAsync(
            _provider.Id,
            _provider.MinimumInterval,
            Arg.Any<EventLease>(),
            Arg.Any<CancellationToken>()
        ).Returns(true);
        _scenario.Checks.CompleteAsync(
            _provider.Id,
            Arg.Any<LeaseId>(),
            _provider.MinimumInterval,
            Arg.Any<CancellationToken>()
        ).Returns(true);
        var reconciliation = new RefundReconciliation(
            [_provider],
            _scenario.Checks,
            _scenario.Evidence,
            _scenario.Processor,
            _scenario.UnitOfWork,
            _scenario.Clock
        );
        _checks = new RequestedRefundCheck(
            [_provider],
            _scenario.Orders,
            _scenario.Checks,
            reconciliation,
            _scenario.Evidence,
            _scenario.Processor,
            _scenario.UnitOfWork,
            _scenario.Clock
        );
    }

    [Fact]
    public async Task Handle_ExpiredWhileLocking_DeniesWithoutProviderRead()
    {
        _scenario.Orders.LoadForRefundAsync(_order.Id, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _scenario.Clock.Advance(TimeSpan.FromMinutes(3));

            return Task.FromResult<Order?>(_order);
        });
        var command = new RequestRefundCheckCommand(_attempt, _actor);

        var result = await new RequestRefundCheckCommandHandler(_checks).Handle(
            command,
            TestContext.Current.CancellationToken
        );

        Assert.IsType<Failure.RefundOperatorDenied>(result.Failure());
        Assert.Null(_order.RefundCheckLease);
        await _provider.DidNotReceive().ReadAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_UnavailableProvider_KeepsAttemptAndSchedule()
    {
        _provider.ReadAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ProviderRefundObservation>(new TimeoutException()));
        var command = new RequestRefundCheckCommand(_attempt, _actor);
        var scheduled = _order.NextRefundCheckAt;

        var result = await new RequestRefundCheckCommandHandler(_checks).Handle(
            command,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(Unit.Value, result.Value());
        Assert.Equal(scheduled, _order.NextRefundCheckAt);
        Assert.Equal(_scenario.Clock.UtcNow, _order.LastRefundCheckAt);
        Assert.Null(_order.RefundCheckLease);
    }

    [Fact]
    public async Task Handle_ProofForAnotherAttempt_KeepsReviewOpen()
    {
        _provider.ReadAsync(Arg.Any<ProviderRefundRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new ProviderRefundObservation.Confirmed(
                PaymentProvider.Fake,
                call.Arg<ProviderRefundRequest>() with { Sequence = _attempt.Sequence + 1 },
                new ProviderEventId("matching-id"),
                ReversalReason.Refund
            ));
        var command = new ConfirmRefundResultCommand(_attempt, "matching-id", "Verified", _actor);

        var result = await new ConfirmRefundResultCommandHandler(_checks).Handle(
            command,
            TestContext.Current.CancellationToken
        );

        Assert.IsType<Failure.RefundPending>(result.Failure());
        Assert.Equal(RefundReviewReason.PaymentMismatch, _order.RefundReviewReason);
        Assert.Null(Assert.Single(_order.ManualRefundAttempts).ConfirmationId);
    }

    [Theory]
    [InlineData("a", true)]
    [InlineData("0_a-B", true)]
    [InlineData("-a", false)]
    [InlineData("a/", false)]
    [InlineData("a.", false)]
    [InlineData("a:", false)]
    [InlineData("a ", false)]
    [InlineData(" b", false)]
    [InlineData("а", false)]
    public void Validate_ConfirmationId_AcceptsOnlyProviderIdentifiers(string id, bool expected)
    {
        var validator = new ConfirmRefundResultCommandValidator();
        var command = new ConfirmRefundResultCommand(_attempt, id, "Approved", _actor);

        var result = validator.Validate(command);

        Assert.Equal(expected, result.IsValid);
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void Validate_ConfirmationIdLength_EnforcesBound(int length, bool expected)
    {
        var command = new ConfirmRefundResultCommand(_attempt, new string('a', length), "Approved", _actor);
        var validator = new ConfirmRefundResultCommandValidator();

        var result = validator.Validate(command);

        Assert.Equal(expected, result.IsValid);
    }
}
