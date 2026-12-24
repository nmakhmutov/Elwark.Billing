using Billing.Application.Payments;
using Billing.Application.Payments.RetryReviewEvent;
using Billing.Application.Tests.Support;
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
        _command = new RetryReviewEventCommand(EventId.New(), _scenario.Clock.GetUtcNow());
        _scenario.Events.FindStateAsync(_command.EventId, Arg.Any<CancellationToken>())
            .Returns(
                new ProviderEventState(ProviderEventStatus.Review, ReviewReason.SecondPayment, _command.UpdatedAt)
            );
    }

    [Fact]
    public async Task Handle_EventStillAsRead_Succeeds()
    {
        Returned(true);

        var result = await HandleAsync();

        Assert.Equal(Mediator.Unit.Value, result.Value());
    }

    [Fact]
    public async Task Handle_EventChangedBeforeTheUpdate_ReturnsConcurrentUpdate()
    {
        Returned(false);

        var result = await HandleAsync();

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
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
