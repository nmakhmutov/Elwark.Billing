using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Maintenance;

public sealed class ClearExpiredCheckoutUrlsCommandHandlerTests
{
    private const int BatchSize = ClearExpiredCheckoutUrlsCommandHandler.BatchSize;
    private const int Remainder = 3;

    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public async Task Handle_FullBatch_ClaimsFurtherBatchesAndReturnsTheTotal()
    {
        var repository = new Repository(BatchSize, BatchSize, Remainder);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(repository, new UnitOfWork(), _clock);

        var result = await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.Equal(2 * BatchSize + Remainder, result.Match(value => value, _ => -1L));
        Assert.Equal(3, repository.Calls.Count);
    }

    [Fact]
    public async Task Handle_ShortBatch_ClaimsOnceWithTheClockTimeAndTheBatchLimit()
    {
        var repository = new Repository(Remainder);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(repository, new UnitOfWork(), _clock);

        await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.Equal((_clock.GetUtcNow(), BatchSize), Assert.Single(repository.Calls));
    }

    [Fact]
    public async Task Handle_BacklogBeyondTheBatchCap_ReturnsThePartialCount()
    {
        const int Cap = ClearExpiredCheckoutUrlsCommandHandler.MaximumBatches;
        var repository = new Repository([.. Enumerable.Repeat(BatchSize, Cap + 1)]);
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(repository, new UnitOfWork(), _clock);

        var result = await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.Equal((long)Cap * BatchSize, result.Match(value => value, _ => -1L));
        Assert.Equal(Cap, repository.Calls.Count);
    }

    [Fact]
    public async Task Handle_ConflictedTransaction_ReturnsConcurrentUpdate()
    {
        var unitOfWork = new UnitOfWork { Conflicts = true };
        var handler = new ClearExpiredCheckoutUrlsCommandHandler(new Repository(Remainder), unitOfWork, _clock);

        var result = await handler.Handle(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        Assert.IsType<Failure.ConcurrentUpdate>(result.Match<object>(value => value, failure => failure));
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

    private sealed class UnitOfWork : IUnitOfWork
    {
        public bool Conflicts { get; init; }

        public async Task<TransactionOutcome<T>.CommitOutcome> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken
        )
        {
            var value = await action(cancellationToken);

            return Conflicts
                ? new TransactionOutcome<T>.Conflicted()
                : TransactionOutcome<T>.Committed.Create(value);
        }

        public Task<TransactionOutcome<T>> TryExecuteAsync<T>(
            Func<CancellationToken, Task<TransactionStep<T>>> action,
            CancellationToken cancellationToken
        ) =>
            throw new InvalidOperationException("The cleanup does not refuse its transaction.");
    }
}
