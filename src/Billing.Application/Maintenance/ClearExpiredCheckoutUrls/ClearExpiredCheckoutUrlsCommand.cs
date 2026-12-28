using Billing.Application.AccountEvents;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Maintenance.ClearExpiredCheckoutUrls;

public sealed record ClearExpiredCheckoutUrlsCommand : ICommand<Result<long>>;

internal sealed class ClearExpiredCheckoutUrlsCommandHandler(
    IExpiredCheckoutUrlRepository repository,
    IAccountSettlementRepository settlements,
    IEnumerable<ICheckoutClosure> closures,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ICommandHandler<ClearExpiredCheckoutUrlsCommand, Result<long>>
{
    internal static readonly TimeSpan ReceiptRetention = TimeSpan.FromDays(30);
    internal static readonly TimeSpan SettlementLease = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(90);
    internal static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(10);
    internal const int BatchSize = 500;
    internal const int MaximumBatches = 200;

    public async ValueTask<Result<long>> Handle(
        ClearExpiredCheckoutUrlsCommand command,
        CancellationToken cancellationToken
    )
    {
        var now = clock.UtcNow;
        var deadline = now + RunBudget;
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
        } while (cleared == BatchSize && batches < MaximumBatches && clock.UtcNow < deadline);

        var cutoff = now - ReceiptRetention;
        for (var batch = 0; batch < MaximumBatches && clock.UtcNow < deadline; batch++)
        {
            var purged = await unitOfWork.ExecuteAsync(
                token => settlements.PurgeReceiptsAsync(cutoff, BatchSize, token),
                cancellationToken
            );
            if (purged is not TransactionOutcome<int>.Committed removed)
                return new Failure.ConcurrentUpdate();
            if (removed.Value < BatchSize)
                break;
        }

        for (var batch = 0; batch < MaximumBatches && clock.UtcNow < deadline; batch++)
        {
            var started = clock.UtcNow;
            var lease = new EventLease(new LeaseId(clock.NewGuid()), started, started + SettlementLease);
            var claim = await unitOfWork.ExecuteAsync(token => settlements.ClaimAsync(lease, token), cancellationToken);
            if (claim is not TransactionOutcome<AccountSettlement?>.Committed claimed)
                return new Failure.ConcurrentUpdate();
            if (claimed.Value is not { } settlement)
                break;

            var unpaid = new Dictionary<CheckoutId, ProviderOrderId>();
            var checkedCheckouts = new HashSet<CheckoutId>();
            foreach (var checkout in settlement.Checkouts)
            {
                var remaining = deadline - clock.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    break;

                checkedCheckouts.Add(checkout.Id);
                var closure = closures.SingleOrDefault(adapter => adapter.Id == checkout.ProviderId);
                if (closure is null)
                    continue;

                var confirmed = await ConfirmAsync(closure, checkout.Id, remaining, cancellationToken);
                if (confirmed is { } order)
                    unpaid.Add(checkout.Id, order);
            }

            var finished = await unitOfWork.TryExecuteAsync<bool>(
                async token =>
                {
                    var current = await settlements.FinishAsync(settlement, unpaid, checkedCheckouts, token);

                    return current
                        ? TransactionStep<bool>.CommitStep.Create(true)
                        : TransactionStep<bool>.RollbackStep.Create(false);
                },
                cancellationToken
            );
            if (finished is TransactionOutcome<bool>.Conflicted or TransactionOutcome<bool>.Duplicated)
                return new Failure.ConcurrentUpdate();
        }

        return new Success<long>(total);
    }

    private async Task<ProviderOrderId?> ConfirmAsync(
        ICheckoutClosure closure,
        CheckoutId checkoutId,
        TimeSpan remaining,
        CancellationToken cancellationToken
    )
    {
        using var budget = new CancellationTokenSource(remaining < ProviderTimeout ? remaining : ProviderTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
        try
        {
            var confirmed = await closure.ConfirmClosedUnpaidAsync(checkoutId, linked.Token);

            return confirmed;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is TimeoutException or HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }
}
