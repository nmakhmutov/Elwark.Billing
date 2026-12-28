using Billing.Application.AccountEvents;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Application.Tests.Behaviors;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Billing.Application.Tests.Maintenance;

public sealed class ClearExpiredCheckoutUrlsCommandHandlerTests
{
    private const int BatchSize = ClearExpiredCheckoutUrlsCommandHandler.BatchSize;
    private const int Remainder = 3;

    private readonly FakeTimeProvider _clock = new();
    private readonly IAccountSettlementRepository _settlements = Substitute.For<IAccountSettlementRepository>();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_ReceiptOverdue_EmitsOnlySafeWarningWhenNeeded(bool overdue)
    {
        _settlements.HasOverdueReceiptsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(overdue);
        var logger = new CapturingLogger<ClearExpiredCheckoutUrlsCommandHandler>();
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            new Repository(0), _settlements, [], new FakeUnitOfWork(), _clock, logger
        );

        await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        if (overdue)
        {
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Equal("Account event receipt cleanup is overdue.", entry.Message);
        }
        else
            Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task Handle_UrlBacklogConsumesItsShare_StillPurgesReceiptsAndClaimsSettlement()
    {
        var repository = Substitute.For<IExpiredCheckoutUrlRepository>();
        repository.ClearAsync(Arg.Any<DateTimeOffset>(), BatchSize, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _clock.Advance(TimeSpan.FromSeconds(31));

                return Task.FromResult(BatchSize);
            });
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            repository, _settlements, [], new FakeUnitOfWork(), _clock,
            NullLogger<ClearExpiredCheckoutUrlsCommandHandler>.Instance
        );

        await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        await _settlements.Received(1).PurgeReceiptsAsync(
            Arg.Any<DateTimeOffset>(), BatchSize, Arg.Any<CancellationToken>()
        );
        await _settlements.Received(1).ClaimAsync(Arg.Any<EventLease>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FullBatch_ClaimsFurtherBatchesAndReturnsTheTotal()
    {
        var repository = new Repository(BatchSize, BatchSize, Remainder);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            repository,
            _settlements,
            [],
            new FakeUnitOfWork(),
            _clock,
            NullLogger<ClearExpiredCheckoutUrlsCommandHandler>.Instance
        );

        var result = await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.Equal(2 * BatchSize + Remainder, result.Match(value => value, _ => -1L));
        Assert.Equal(3, repository.Calls.Count);
    }

    [Fact]
    public async Task Handle_ShortBatch_ClaimsOnceWithTheClockTimeAndTheBatchLimit()
    {
        var repository = new Repository(Remainder);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            repository,
            _settlements,
            [],
            new FakeUnitOfWork(),
            _clock,
            NullLogger<ClearExpiredCheckoutUrlsCommandHandler>.Instance
        );

        await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.Equal((_clock.GetUtcNow(), BatchSize), Assert.Single(repository.Calls));
    }

    [Fact]
    public async Task Handle_BacklogBeyondTheBatchCap_ReturnsThePartialCount()
    {
        const int Cap = ClearExpiredCheckoutUrlsCommandHandler.MaximumBatches;
        var repository = new Repository([.. Enumerable.Repeat(BatchSize, Cap + 1)]);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            repository,
            _settlements,
            [],
            new FakeUnitOfWork(),
            _clock,
            NullLogger<ClearExpiredCheckoutUrlsCommandHandler>.Instance
        );

        var result = await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.Equal((long)Cap * BatchSize, result.Match(value => value, _ => -1L));
        Assert.Equal(Cap, repository.Calls.Count);
    }

    [Fact]
    public async Task Handle_ConflictedTransaction_ReturnsConcurrentUpdate()
    {
        var unitOfWork = new FakeUnitOfWork { LosesPlainCommits = true };
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            new Repository(Remainder),
            _settlements,
            [],
            unitOfWork,
            _clock,
            NullLogger<ClearExpiredCheckoutUrlsCommandHandler>.Instance
        );

        var result = await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.IsType<Failure.ConcurrentUpdate>(result.Match<object>(value => value, failure => failure));
    }

    [Fact]
    public async Task Handle_ProviderTimeout_FinishesWithoutUnpaidConfirmation()
    {
        var checkout = new ClosingCheckout(CheckoutId.New(), new ProviderId("provider"));
        var claim = new AccountSettlement(new AccountId(42), LeaseId.New(), [checkout]);
        _settlements.ClaimAsync(Arg.Any<EventLease>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<AccountSettlement?>(claim), Task.FromResult<AccountSettlement?>(null));
        var closure = Substitute.For<ICheckoutClosure>();
        closure.Id.Returns(checkout.ProviderId);
        closure.ConfirmClosedUnpaidAsync(checkout.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ProviderOrderId?>(new TimeoutException()));
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            new Repository(0), _settlements, [closure], new FakeUnitOfWork(), _clock,
            NullLogger<ClearExpiredCheckoutUrlsCommandHandler>.Instance
        );

        await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        await _settlements.Received(1).FinishAsync(
            claim,
            Arg.Is<IReadOnlyDictionary<CheckoutId, ProviderOrderId>>(items => !items.ContainsKey(checkout.Id)),
            Arg.Is<IReadOnlySet<CheckoutId>>(items => items.Contains(checkout.Id)),
            Arg.Any<CancellationToken>()
        );
    }

    private sealed class Repository(params int[] batches) : IExpiredCheckoutUrlRepository
    {
        private readonly Queue<int> _batches = new(batches);

        public List<(DateTimeOffset Now, int Limit)> Calls { get; } = [];

        public Task<int> ClearAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
        {
            Calls.Add((now, limit));

            return Task.FromResult(_batches.Dequeue());
        }
    }
}
