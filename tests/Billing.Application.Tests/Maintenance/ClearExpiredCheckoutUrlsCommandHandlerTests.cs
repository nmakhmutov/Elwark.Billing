using Billing.Application.AccountEvents;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Billing.Application.Tests.Maintenance;

public sealed class ClearExpiredCheckoutUrlsCommandHandlerTests
{
    private const int BatchSize = ClearExpiredCheckoutUrlsCommandHandler.BatchSize;
    private const int Remainder = 3;

    private readonly FakeTimeProvider _clock = new();
    private readonly IAccountSettlementRepository _settlements = Substitute.For<IAccountSettlementRepository>();

    [Fact]
    public async Task Handle_FullBatch_ClaimsFurtherBatchesAndReturnsTheTotal()
    {
        var repository = new Repository(BatchSize, BatchSize, Remainder);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(
            repository,
            _settlements,
            [],
            new FakeUnitOfWork(),
            _clock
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
            _clock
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
            _clock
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
            _clock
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
            new Repository(0), _settlements, [closure], new FakeUnitOfWork(), _clock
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
