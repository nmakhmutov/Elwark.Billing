using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Maintenance.ClearExpiredCheckoutUrls;

public sealed record ClearExpiredCheckoutUrlsCommand : ICommand<Result<long>>;

internal sealed class ClearExpiredCheckoutUrlsCommandHandler(
    IExpiredCheckoutUrlRepository repository,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ICommandHandler<ClearExpiredCheckoutUrlsCommand, Result<long>>
{
    internal const int BatchSize = 500;
    internal const int MaximumBatches = 200;

    public async ValueTask<Result<long>> Handle(
        ClearExpiredCheckoutUrlsCommand command,
        CancellationToken cancellationToken
    )
    {
        var now = clock.UtcNow;
        var total = 0L;
        var batches = 0;
        int? cleared;
        do
        {
            var outcome = await unitOfWork.ExecuteAsync(
                token => repository.ClearAsync(now, BatchSize, token),
                cancellationToken
            );
            cleared = outcome switch
            {
                TransactionOutcome<int>.Committed committed => committed.Value,
                TransactionOutcome<int>.Conflicted or TransactionOutcome<int>.Duplicated => null
            };
            if (cleared is null)
                return new Failure.ConcurrentUpdate();

            total += cleared.Value;
            batches++;
        } while (cleared == BatchSize && batches < MaximumBatches);

        return new Success<long>(total);
    }
}
