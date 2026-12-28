using Billing.Application.Payments;
using Billing.Application.Payments.ProcessProviderEvents;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using NSubstitute;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Tests.Payments;

public sealed class ProcessProviderEventsCommandHandlerTests
{
    private const int FullBatch = ProcessProviderEventsCommandHandler.BatchSize;

    private readonly PaymentScenario _scenario = new();

    [Fact]
    public async Task Handle_FullBatch_ClaimsTheNextOne()
    {
        _scenario.Events.ClaimDueAsync(Arg.Any<EventLease>(), FullBatch, Arg.Any<CancellationToken>())
            .Returns(Batch(FullBatch), Batch(1));

        var result = await ProcessAsync();

        Assert.Equal(new ProviderEventsRun(FullBatch + 1, 0), result.Value());
    }

    [Fact]
    public async Task Handle_PartialBatch_StopsAfterIt()
    {
        _scenario.Events.ClaimDueAsync(Arg.Any<EventLease>(), FullBatch, Arg.Any<CancellationToken>())
            .Returns(Batch(FullBatch - 1), Batch(1));

        var result = await ProcessAsync();

        Assert.Equal(new ProviderEventsRun(FullBatch - 1, 0), result.Value());
    }

    [Fact]
    public async Task Handle_RunBudgetSpent_LeavesTheRestForTheNextRun()
    {
        _scenario.Events.ClaimDueAsync(Arg.Any<EventLease>(), FullBatch, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _scenario.Clock.Advance(ProcessProviderEventsCommandHandler.RunBudget);

                return Batch(FullBatch);
            });

        var result = await ProcessAsync();

        Assert.Equal(new ProviderEventsRun(FullBatch, 0), result.Value());
    }

    [Fact]
    public async Task Handle_UnreadableRowsInAFullBatch_ClaimsTheNextOne()
    {
        var first = new ClaimedProviderEvents(Batch(FullBatch - 1).Readable, [EventId.New()]);
        _scenario.Events.ClaimDueAsync(Arg.Any<EventLease>(), FullBatch, Arg.Any<CancellationToken>())
            .Returns(first, Batch(1));

        var result = await ProcessAsync();

        Assert.Equal(new ProviderEventsRun(FullBatch, 0), result.Value());
    }

    [Fact]
    public async Task Handle_HeldEvents_ExpiresThoseOlderThanTheLimit()
    {
        _scenario.Events.ClaimDueAsync(Arg.Any<EventLease>(), FullBatch, Arg.Any<CancellationToken>())
            .Returns(Batch(0));
        var now = _scenario.Clock.GetUtcNow();

        await ProcessAsync();

        await _scenario.Events.Received(1)
            .ExpireHeldAsync(
                now - ProviderEventProcessor.HeldLimit,
                now,
                ProviderEventProcessor.ExpiryLimit,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Handle_ClaimConflicts_ReturnsConcurrentUpdate()
    {
        _scenario.UnitOfWork.LosesPlainCommits = true;

        var result = await ProcessAsync();

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
    }

    private static ClaimedProviderEvents Batch(int size)
    {
        var claims = Enumerable.Range(0, size)
            .Select(index => new ClaimedProviderEvent(
                EventId.New(),
                PaymentProvider.Fake,
                PaymentNotification.Reversed.Create(
                    new ProviderEventId($"refunded-{index}"),
                    new ProviderOrderId(PaymentScenario.ProviderOrder),
                    PaymentScenario.Price,
                    null,
                    ReversalReason.Refund
                ),
                0
            ))
            .ToArray();

        return new ClaimedProviderEvents(claims, []);
    }

    private async Task<Result<ProviderEventsRun>> ProcessAsync()
    {
        var handler = new ProcessProviderEventsCommandHandler(
            _scenario.Processor,
            new Billing.Application.Payments.RefundChecks.RefundReconciliation(
                [], _scenario.Checks, _scenario.Evidence, _scenario.Processor, _scenario.UnitOfWork, _scenario.Clock),
            _scenario.Events,
            _scenario.UnitOfWork,
            _scenario.Clock
        );

        var result = await handler.Handle(new ProcessProviderEventsCommand(), TestContext.Current.CancellationToken);

        return result;
    }
}
