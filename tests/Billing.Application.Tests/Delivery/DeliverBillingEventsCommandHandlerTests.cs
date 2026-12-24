using Billing.Application.Delivery;
using Billing.Application.Delivery.DeliverBillingEvents;
using Billing.Application.Payments;
using Billing.Application.Tests.Behaviors;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Orders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Tests.Delivery;

public sealed class DeliverBillingEventsCommandHandlerTests
{
    private const string Status = "Unavailable";
    private const int Attempts = 2;

    private static readonly ProductId Folio = new("folio");
    private static readonly ProductId Fit = new("fit");
    private static readonly TimeSpan ThirdDelay = TimeSpan.FromMinutes(4);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly IOutboxRepository _outbox = Substitute.For<IOutboxRepository>();
    private readonly IOutboxReader _reader = Substitute.For<IOutboxReader>();
    private readonly IBillingEventSender _sender = Substitute.For<IBillingEventSender>();
    private readonly CapturingLogger<DeliverBillingEventsCommandHandler> _logger = new();

    public DeliverBillingEventsCommandHandlerTests()
    {
        _sender.Products.Returns([Folio]);
        _reader.ReadBacklogAsync(Arg.Any<CancellationToken>())
            .Returns([]);
        _outbox.ClaimDueAsync(Arg.Any<ProductId>(), Arg.Any<EventLease>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(Batch());
        _outbox.RemoveAsync(default, default, default, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(true);
        _outbox.RescheduleAsync(default, default, default, default, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(true);
        _outbox.ReleaseAsync(default, default, default, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs(true);
    }

    [Fact]
    public async Task Handle_AcknowledgedEvent_RemovesIt()
    {
        var claim = Claim(Folio);
        Claims(Folio, Batch(claim));
        Answers(new DeliveryResult.Acknowledged());

        var result = await HandleAsync();

        Assert.Equal(new DeliveryRun(1, 0), result.Value());
        await _outbox.Received(1)
            .RemoveAsync(claim.Event.Id, Arg.Any<LeaseId>(), _clock.GetUtcNow(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FailedEvent_ReschedulesItWithTheBackoff()
    {
        var claim = Claim(Folio);
        Claims(Folio, Batch(claim));
        Answers(DeliveryResult.Failed.Create(Status));

        var result = await HandleAsync();

        Assert.Equal(new DeliveryRun(0, 1), result.Value());
        await _outbox.Received(1)
            .RescheduleAsync(
                claim.Event.Id,
                Arg.Any<LeaseId>(),
                _clock.GetUtcNow(),
                _clock.GetUtcNow() + ThirdDelay,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Handle_CredentialsRefused_ReleasesTheEventWithoutBackoff()
    {
        var claim = Claim(Folio);
        Claims(Folio, Batch(claim));
        Answers(DeliveryResult.CredentialsRefused.Create(Status));

        await HandleAsync();

        await _outbox.Received(1)
            .ReleaseAsync(claim.Event.Id, Arg.Any<LeaseId>(), _clock.GetUtcNow(), Arg.Any<CancellationToken>());
        await _outbox.DidNotReceiveWithAnyArgs()
            .RescheduleAsync(default, default, default, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ProductNotContacted_ReleasesItsEventsUncounted()
    {
        Claims(Folio, Batch(Claim(Folio), Claim(Folio)));
        Answers(DeliveryResult.NotContacted.Create(Status));

        var result = await HandleAsync();

        Assert.Equal(new DeliveryRun(0, 0), result.Value());
        await _outbox.ReceivedWithAnyArgs(2)
            .ReleaseAsync(default, default, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ProductNotContacted_ReportsItOnce()
    {
        Claims(Folio, Batch(Claim(Folio), Claim(Folio)));
        Answers(DeliveryResult.NotContacted.Create(Status));

        await HandleAsync();

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
    }

    [Fact]
    public async Task Handle_UnreadableEvent_ReschedulesItAndLogsAnError()
    {
        var unreadable = new UnreadableBillingEvent(EventId.New(), OrderId.New(), Attempts);
        Claims(Folio, new ClaimedBillingEvents([], [unreadable]));

        await HandleAsync();

        await _outbox.Received(1)
            .RescheduleAsync(
                unreadable.Id,
                Arg.Any<LeaseId>(),
                _clock.GetUtcNow(),
                _clock.GetUtcNow() + ThirdDelay,
                Arg.Any<CancellationToken>()
            );
        var error = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains(unreadable.Id.ToString(), error.Message, StringComparison.Ordinal);
        Assert.Contains(unreadable.OrderId.ToString(), error.Message, StringComparison.Ordinal);
        await _sender.DidNotReceiveWithAnyArgs()
            .SendAsync(default, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SlowProduct_DoesNotHoldBackAnother()
    {
        _sender.Products.Returns([Folio, Fit]);
        Claims(Folio, Batch(Claim(Folio)));
        Claims(Fit, Batch(Claim(Fit)), Batch(Claim(Fit)));
        var slow = new TaskCompletionSource<DeliveryResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _sender.SendAsync(Folio, Arg.Any<BillingEvent>(), Arg.Any<CancellationToken>())
            .Returns(slow.Task);
        _sender.SendAsync(Fit, Arg.Any<BillingEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DeliveryResult.Acknowledged());

        var running = HandleAsync().AsTask();

        await _sender.Received(2)
            .SendAsync(Fit, Arg.Any<BillingEvent>(), Arg.Any<CancellationToken>());
        Assert.False(running.IsCompleted);
        slow.SetResult(new DeliveryResult.Acknowledged());
        Assert.Equal(new DeliveryRun(3, 0), (await running).Value());
    }

    [Fact]
    public async Task Handle_DatabaseStepInProgress_HoldsBackTheStepOfAnotherProduct()
    {
        _sender.Products.Returns([Folio, Fit]);
        var claim = new TaskCompletionSource<ClaimedBillingEvents>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        _outbox.ClaimDueAsync(Folio, Arg.Any<EventLease>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(claim.Task);

        var running = HandleAsync().AsTask();

        await _outbox.DidNotReceive()
            .ClaimDueAsync(Fit, Arg.Any<EventLease>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        claim.SetResult(Batch());
        await running;
        await _outbox.Received(1)
            .ClaimDueAsync(Fit, Arg.Any<EventLease>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_RunBudgetSpent_ClaimsNoFurtherBatch()
    {
        Claims(Folio, Batch(Claim(Folio)), Batch(Claim(Folio)));
        _sender.SendAsync(Folio, Arg.Any<BillingEvent>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _clock.Advance(DeliverBillingEventsCommandHandler.RunBudget);

                return new DeliveryResult.Acknowledged();
            });

        var result = await HandleAsync();

        Assert.Equal(new DeliveryRun(1, 0), result.Value());
    }

    [Fact]
    public async Task Handle_NothingToDeliver_LogsNoRunSummary()
    {
        await HandleAsync();

        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public async Task Handle_BacklogStillThereOnTheNextRun_WarnsOnce()
    {
        _reader.ReadBacklogAsync(Arg.Any<CancellationToken>())
            .Returns([new OutboxBacklog(Fit, 1, _clock.GetUtcNow())]);
        var warnings = new BacklogWarnings(_clock);
        await HandleAsync(warnings);

        await HandleAsync(warnings);

        Assert.Single(_logger.Entries);
    }

    [Fact]
    public async Task Handle_ClaimConflicted_ReturnsConcurrentUpdate()
    {
        var handler = Handler(new BacklogWarnings(_clock), new FakeUnitOfWork { LosesPlainCommits = true });

        var result = await handler.Handle(new DeliverBillingEventsCommand(), TestContext.Current.CancellationToken);

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
    }

    private static ClaimedBillingEvent Claim(ProductId product) =>
        new(
            product,
            new BillingEvent.PurchaseReversed(EventId.New(), OrderId.New(), ReversalReason.Refund, default),
            Attempts
        );

    private static ClaimedBillingEvents Batch(params ClaimedBillingEvent[] claims) =>
        new(claims, []);

    private void Claims(ProductId product, ClaimedBillingEvents first, params ClaimedBillingEvents[] next) =>
        _outbox.ClaimDueAsync(product, Arg.Any<EventLease>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(first, [.. next, Batch()]);

    private void Answers(DeliveryResult result) =>
        _sender.SendAsync(Arg.Any<ProductId>(), Arg.Any<BillingEvent>(), Arg.Any<CancellationToken>())
            .Returns(result);

    private DeliverBillingEventsCommandHandler Handler(BacklogWarnings warnings, FakeUnitOfWork unitOfWork) =>
        new(_outbox, _reader, _sender, unitOfWork, warnings, _clock, _logger);

    private ValueTask<Result<DeliveryRun>> HandleAsync(BacklogWarnings? warnings = null) =>
        Handler(warnings ?? new BacklogWarnings(_clock), new FakeUnitOfWork())
            .Handle(new DeliverBillingEventsCommand(), TestContext.Current.CancellationToken);
}
