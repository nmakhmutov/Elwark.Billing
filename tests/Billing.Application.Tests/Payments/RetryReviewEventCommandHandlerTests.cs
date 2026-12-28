using Billing.Application.Payments;
using Billing.Application.Payments.RetryReviewEvent;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Tests.Payments;

public sealed class RetryReviewEventCommandHandlerTests
{
    private readonly PaymentScenario _scenario = new();
    private readonly RetryReviewEventCommand _command;

    public RetryReviewEventCommandHandlerTests()
    {
        var now = _scenario.Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(5), true, true, true);
        _command = new RetryReviewEventCommand(EventId.New(), now, actor);
        var state = new ProviderEventState(ProviderEventStatus.Review, ReviewReason.SecondPayment, now);
        _scenario.Events.FindStateAsync(_command.EventId, Arg.Any<CancellationToken>()).Returns(state);
        _scenario.Events.LockStateAsync(_command.EventId, Arg.Any<CancellationToken>()).Returns(state);
    }

    [Fact]
    public async Task Handle_EventChangedBeforeTheUpdate_ReturnsConcurrentUpdate()
    {
        Returned(false);

        var result = await HandleAsync();

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
    }

    [Fact]
    public async Task Handle_ConfirmationExpiresDuringLockWait_RefusesBeforeUpdate()
    {
        var state = new ProviderEventState(ProviderEventStatus.Review, ReviewReason.SecondPayment, _command.UpdatedAt);
        _scenario.Events.LockStateAsync(_command.EventId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _scenario.Clock.Advance(TimeSpan.FromSeconds(121));

                return state;
            });

        var result = await HandleAsync();

        Assert.IsType<Failure.WriteOperatorDenied>(result.Failure());
        await _scenario.Events.DidNotReceiveWithAnyArgs().ReturnToQueueAsync(
            default,
            default,
            default,
            TestContext.Current.CancellationToken
        );
    }

    [Fact]
    public async Task Handle_ReasonChangedWhileWaitingForLock_RefusesBeforeUpdate()
    {
        var changed = new ProviderEventState(ProviderEventStatus.Review, ReviewReason.Unreadable, _command.UpdatedAt);
        _scenario.Events.LockStateAsync(_command.EventId, Arg.Any<CancellationToken>()).Returns(changed);

        var result = await HandleAsync();

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
        await _scenario.Events.DidNotReceiveWithAnyArgs().ReturnToQueueAsync(
            default,
            default,
            default,
            TestContext.Current.CancellationToken
        );
    }

    private void Returned(bool returned) =>
        _scenario.Events.ReturnToQueueAsync(
                _command.EventId,
                _command.UpdatedAt,
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(returned);

    private ValueTask<Result<Mediator.Unit>> HandleAsync() =>
        new RetryReviewEventCommandHandler(
                _scenario.Events,
                _scenario.UnitOfWork,
                _scenario.Clock,
                NullLogger<RetryReviewEventCommandHandler>.Instance
            )
            .Handle(_command, TestContext.Current.CancellationToken);
}
