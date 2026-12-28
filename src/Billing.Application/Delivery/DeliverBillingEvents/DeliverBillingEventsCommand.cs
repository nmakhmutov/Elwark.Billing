using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Extensions;
using Mediator;
using Microsoft.Extensions.Logging;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Delivery.DeliverBillingEvents;

public sealed record DeliverBillingEventsCommand : ICommand<Result<DeliveryRun>>;

internal sealed partial class DeliverBillingEventsCommandHandler(
    IOutboxRepository outbox,
    IOutboxReader reader,
    IBillingEventSender sender,
    IUnitOfWork unitOfWork,
    BacklogWarnings warnings,
    TimeProvider clock,
    ILogger<DeliverBillingEventsCommandHandler> logger
) : ICommandHandler<DeliverBillingEventsCommand, Result<DeliveryRun>>
{
    internal const int BatchSize = 10;
    internal const int RunLimitPerProduct = 100;

    internal static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(15);

    private const int DoublingLimit = 5;

    public async ValueTask<Result<DeliveryRun>> Handle(
        DeliverBillingEventsCommand command,
        CancellationToken cancellationToken
    )
    {
        var started = clock.UtcNow;
        using var database = new SemaphoreSlim(1, 1);
        var deliveries = sender.Products
            .Select(product => DeliverAsync(product, started, database, cancellationToken))
            .ToArray();
        var runs = await Task.WhenAll(deliveries);
        if (runs.Any(run => run.Conflicted))
            return new Failure.ConcurrentUpdate();

        var delivered = runs.Sum(run => run.Delivered);
        var retried = runs.Sum(run => run.RetryScheduled);
        await ReportBacklogAsync(cancellationToken);
        if (delivered > 0 || retried > 0)
            LogRun(delivered, retried);

        return new Success<DeliveryRun>(new DeliveryRun(delivered, retried));
    }

    private async Task<ProductRun> DeliverAsync(
        ProductId product,
        DateTimeOffset started,
        SemaphoreSlim database,
        CancellationToken cancellationToken
    )
    {
        var claimed = 0;
        var delivered = 0L;
        var retried = 0L;
        var proceed = true;
        while (proceed && claimed < RunLimitPerProduct && clock.UtcNow - started < RunBudget)
        {
            EventLease? lease = null;
            var limit = Math.Min(BatchSize, RunLimitPerProduct - claimed);
            var claim = await ExclusivelyAsync(
                database,
                token =>
                {
                    var now = clock.UtcNow;
                    if (now - started >= RunBudget)
                        return Task.FromResult(new ClaimedBillingEvents([], []));

                    lease = new EventLease(new LeaseId(clock.NewGuid()), now, now + LeaseDuration);

                    return outbox.ClaimDueAsync(product, lease, limit, token);
                },
                cancellationToken
            );
            var batch = claim switch
            {
                TransactionOutcome<ClaimedBillingEvents>.Committed committed => committed.Value,
                TransactionOutcome<ClaimedBillingEvents>.Conflicted
                    or TransactionOutcome<ClaimedBillingEvents>.Duplicated => null
            };
            if (batch is null)
                return new ProductRun(delivered, retried, true);
            if (lease is null)
                break;

            claimed += batch.Readable.Count + batch.Unreadable.Count;
            foreach (var unreadable in batch.Unreadable)
                retried += await PostponeAsync(product, unreadable, lease.Id, database, cancellationToken) ? 1 : 0;

            if (LeaseExpiring(lease))
                break;

            var ids = batch.Readable.Select(item => item.Event.Id).ToArray();
            var retained = await ExclusivelyAsync(database,
                token => outbox.RetainedAsync(ids, lease.Id, clock.UtcNow, token), cancellationToken);
            if (retained is not TransactionOutcome<IReadOnlyList<EventId>>.Committed current)
                return new ProductRun(delivered, retried, true);

            var sends = batch.Readable
                .Where(item => current.Value.Contains(item.Event.Id))
                .Select(item => SendAsync(item, lease, cancellationToken))
                .ToArray();
            var acknowledged = false;
            var halted = false;
            string? notContacted = null;
            await foreach (var send in Task.WhenEach(sends).WithCancellation(cancellationToken))
            {
                var (item, result) = await send;
                var settled = await SettleAsync(item, lease.Id, result, database, cancellationToken);
                switch (result)
                {
                    case DeliveryResult.Acknowledged:
                        acknowledged = true;
                        delivered += settled ? 1 : 0;
                        break;
                    case DeliveryResult.Failed or DeliveryResult.Rejected:
                        retried += settled ? 1 : 0;
                        break;
                    case DeliveryResult.CredentialsRefused:
                        halted = true;
                        retried += settled ? 1 : 0;
                        break;
                    case DeliveryResult.NotContacted unreached:
                        halted = true;
                        notContacted = unreached.Status;
                        break;
                }
            }

            if (notContacted is not null)
                LogNotContacted(product, notContacted);

            proceed = !halted && (acknowledged || batch.Readable.IsEmpty && batch.Unreadable.IsNotEmpty);
        }

        return new ProductRun(delivered, retried, false);
    }

    private async Task<TransactionOutcome<T>.CommitOutcome> ExclusivelyAsync<T>(
        SemaphoreSlim database,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken
    )
    {
        await database.WaitAsync(cancellationToken);
        try
        {
            var outcome = await unitOfWork.ExecuteAsync(action, cancellationToken);

            return outcome;
        }
        finally
        {
            database.Release();
        }
    }

    private async Task<(ClaimedBillingEvent Claim, DeliveryResult Result)> SendAsync(
        ClaimedBillingEvent claim,
        EventLease lease,
        CancellationToken cancellationToken
    )
    {
        if (LeaseExpiring(lease))
            return (claim, DeliveryResult.NotContacted.Create("LeaseExpiring"));

        var result = await sender.SendAsync(claim.ProductId, claim.Event, cancellationToken);

        return (claim, result);
    }

    private bool LeaseExpiring(EventLease lease) =>
        clock.UtcNow + IBillingEventSender.MaximumDuration + TimeSpan.FromSeconds(1) >= lease.Until;

    private async Task<bool> PostponeAsync(
        ProductId product,
        UnreadableBillingEvent unreadable,
        LeaseId lease,
        SemaphoreSlim database,
        CancellationToken cancellationToken
    )
    {
        LogUnreadable(product, unreadable.Id, unreadable.OrderId, unreadable.Attempts + 1);
        var postponed = await ExclusivelyAsync(
            database,
            token => RescheduleAsync(unreadable.Id, unreadable.Attempts, lease, token),
            cancellationToken
        );

        return Owned(postponed, product, unreadable.Id, unreadable.OrderId);
    }

    private async Task<bool> SettleAsync(
        ClaimedBillingEvent claim,
        LeaseId lease,
        DeliveryResult result,
        SemaphoreSlim database,
        CancellationToken cancellationToken
    )
    {
        var id = claim.Event.Id;
        var attempt = claim.Attempts + 1;
        switch (result)
        {
            case DeliveryResult.Failed failed:
                LogFailed(claim.ProductId, id, claim.Event.OrderId, failed.Status, attempt);
                break;
            case DeliveryResult.CredentialsRefused refused:
                LogFailed(claim.ProductId, id, claim.Event.OrderId, refused.Status, attempt);
                break;
            case DeliveryResult.Rejected rejected:
                LogRejected(claim.ProductId, id, claim.Event.OrderId, rejected.Status, attempt);
                break;
            case DeliveryResult.Acknowledged or DeliveryResult.NotContacted:
                break;
        }

        var settled = await ExclusivelyAsync(
            database,
            token => result switch
            {
                DeliveryResult.Acknowledged => outbox.RemoveAsync(id, lease, clock.UtcNow, token),
                DeliveryResult.Failed or DeliveryResult.Rejected => RescheduleAsync(id, claim.Attempts, lease, token),
                DeliveryResult.CredentialsRefused or DeliveryResult.NotContacted =>
                    outbox.ReleaseAsync(id, lease, clock.UtcNow, token)
            },
            cancellationToken
        );

        return Owned(settled, claim.ProductId, id, claim.Event.OrderId);
    }

    private bool Owned(
        TransactionOutcome<bool>.CommitOutcome outcome,
        ProductId product,
        EventId id,
        OrderId orderId
    )
    {
        var owned = outcome is TransactionOutcome<bool>.Committed { Value: true };
        if (!owned)
            LogLeaseLost(product, id, orderId);

        return owned;
    }

    private Task<bool> RescheduleAsync(
        EventId id,
        int attempts,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var doublings = Math.Min(attempts, DoublingLimit);
        var delay = TimeSpan.FromTicks(Math.Min(FirstDelay.Ticks << doublings, LongestDelay.Ticks));
        var now = clock.UtcNow;

        return outbox.RescheduleAsync(id, lease, now, now + delay, cancellationToken);
    }

    private async Task ReportBacklogAsync(CancellationToken cancellationToken)
    {
        var backlog = await reader.ReadBacklogAsync(cancellationToken);
        var now = clock.UtcNow;
        var troubled = new Dictionary<BacklogProblem, OutboxBacklog>();
        foreach (var entry in backlog)
        {
            if (!sender.Products.Contains(entry.ProductId))
                troubled[new BacklogProblem(entry.ProductId, BacklogCondition.NoEndpoint)] = entry;
            else if (now - entry.OldestOccurredAt > StuckAfter)
                troubled[new BacklogProblem(entry.ProductId, BacklogCondition.Stuck)] = entry;
        }

        foreach (var problem in warnings.Due(troubled.Keys))
        {
            var entry = troubled[problem];
            var age = (long)(now - entry.OldestOccurredAt).TotalSeconds;
            if (problem.Condition == BacklogCondition.NoEndpoint)
                LogNoEndpoint(entry.ProductId, entry.Count, age);
            else
                LogStuck(entry.ProductId, entry.Count, age);
        }
    }

    [LoggerMessage(LogLevel.Information, "Delivered {DeliveredCount} billing events, {RetryCount} await a retry")]
    private partial void LogRun(long deliveredCount, long retryCount);

    [LoggerMessage(
        LogLevel.Warning,
        "Product {ProductId} did not acknowledge event {BillingEventId} of order {OrderId}: {Status}, attempt {Attempt}"
    )]
    private partial void LogFailed(
        ProductId productId,
        EventId billingEventId,
        OrderId orderId,
        string status,
        int attempt
    );

    [LoggerMessage(
        LogLevel.Error,
        "Product {ProductId} rejects event {BillingEventId} of order {OrderId}: {Status}, attempt {Attempt}"
    )]
    private partial void LogRejected(
        ProductId productId,
        EventId billingEventId,
        OrderId orderId,
        string status,
        int attempt
    );

    [LoggerMessage(
        LogLevel.Error,
        "The stored event {BillingEventId} of order {OrderId} for product {ProductId} cannot be read, attempt {Attempt}"
    )]
    private partial void LogUnreadable(ProductId productId, EventId billingEventId, OrderId orderId, int attempt);

    [LoggerMessage(
        LogLevel.Warning,
        "Product {ProductId} was not contacted, its events wait for the next run: {Status}"
    )]
    private partial void LogNotContacted(ProductId productId, string status);

    [LoggerMessage(
        LogLevel.Warning,
        "The lease on event {BillingEventId} of order {OrderId} for product {ProductId} was lost"
    )]
    private partial void LogLeaseLost(ProductId productId, EventId billingEventId, OrderId orderId);

    [LoggerMessage(
        LogLevel.Warning,
        "Product {ProductId} has no events endpoint: {Count} events wait, the oldest for {AgeSeconds} seconds"
    )]
    private partial void LogNoEndpoint(ProductId productId, long count, long ageSeconds);

    [LoggerMessage(
        LogLevel.Warning,
        "Delivery to product {ProductId} is stuck: {Count} events wait, the oldest for {AgeSeconds} seconds"
    )]
    private partial void LogStuck(ProductId productId, long count, long ageSeconds);
}
