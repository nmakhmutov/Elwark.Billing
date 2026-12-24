using Billing.Application.Checkouts;
using Billing.Application.Orders;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Mediator;
using Microsoft.Extensions.Logging;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Payments;

internal sealed partial class ProviderEventProcessor(
    IProviderEventRepository events,
    ICheckoutRepository checkouts,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<ProviderEventProcessor> logger
)
{
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan HeldLimit = TimeSpan.FromDays(7);

    internal const int AttemptLimit = 100;
    internal const int ExpiryLimit = 100;

    private const int DoublingLimit = 5;

    public EventLease NewLease()
    {
        var now = clock.UtcNow;

        return new EventLease(new LeaseId(clock.NewGuid()), now, now + LeaseDuration);
    }

    public async Task<Result<Unit>> AcceptAsync(
        ProviderId provider,
        PaymentNotification notification,
        CancellationToken cancellationToken
    )
    {
        var stored = await unitOfWork.ExecuteAsync(
            token => StoreAsync(provider, notification, token),
            cancellationToken
        );
        if (stored is TransactionOutcome<EventId?>.Conflicted)
            return new Failure.ConcurrentUpdate();

        await AttemptAsync(provider, notification.EventId, cancellationToken);

        return new Success<Unit>(Unit.Value);
    }

    public async Task<ProcessingOutcome> ProcessAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        using var budget = new CancellationTokenSource(Budget, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
        try
        {
            var outcome = await ApplyAsync(claim, lease, linked.Token);

            return outcome;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(claim.ProviderId, claim.Id, exception.GetType().Name);
            var retried = await RetryAsync(claim, lease, cancellationToken);

            return retried;
        }
    }

    public void ReportUnreadable(IReadOnlyList<EventId> ids)
    {
        foreach (var id in ids)
            LogUnreadable(id, ReviewReason.Unreadable);
    }

    public async Task ExpireHeldAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var expired = await unitOfWork.ExecuteAsync(
            token => events.ExpireHeldAsync(now - HeldLimit, now, ExpiryLimit, token),
            cancellationToken
        );
        if (expired is not TransactionOutcome<IReadOnlyList<EventId>>.Committed committed)
            return;

        foreach (var id in committed.Value)
            LogExpired(id, ReviewReason.PaymentNotReceived);
    }

    private async Task<EventId?> StoreAsync(
        ProviderId provider,
        PaymentNotification notification,
        CancellationToken cancellationToken
    )
    {
        if (await events.ExistsAsync(provider, notification.EventId, cancellationToken))
            return null;

        if (notification is PaymentNotification.Reversed)
            await orders.LockAsync(provider, notification.OrderId, cancellationToken);

        var now = clock.UtcNow;
        var id = new EventId(clock.NewGuid());
        events.Add(id, provider, notification, now);

        return id;
    }

    private async Task AttemptAsync(
        ProviderId provider,
        ProviderEventId eventId,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var lease = NewLease();
            var claimed = await unitOfWork.ExecuteAsync(
                token => events.ClaimAsync(provider, eventId, lease, token),
                cancellationToken
            );
            if (claimed is not TransactionOutcome<ClaimedProviderEvents>.Committed committed)
                return;

            ReportUnreadable(committed.Value.Unreadable);
            foreach (var claim in committed.Value.Readable)
                await ProcessAsync(claim, lease.Id, cancellationToken);
        }
        catch (Exception exception)
        {
            LogPostponed(provider, exception.GetType().Name);
        }
    }

    private async Task<ProcessingOutcome> ApplyAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var applied = claim.Notification switch
        {
            PaymentNotification.Paid paid => await PayAsync(claim, paid, lease, cancellationToken),
            PaymentNotification.Declined declined => await DeclineAsync(claim, declined, lease, cancellationToken),
            PaymentNotification.Reversed reversed => await ReverseAsync(claim, reversed, lease, cancellationToken)
        };

        return applied;
    }

    private async Task<ProcessingOutcome> PayAsync(
        ClaimedProviderEvent claim,
        PaymentNotification.Paid paid,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var payment = new PaymentConfirmation(claim.ProviderId, paid.OrderId, paid.Amount, paid.Item);
        var confirmed = await unitOfWork.TryExecuteAsync<SettlementStep>(
            token => ConfirmAsync(claim, paid.CheckoutId, payment, lease, token),
            cancellationToken
        );

        var continued = await ContinueAsync(claim, lease, confirmed, PayOrderAsync, cancellationToken);

        return continued;
    }

    private async Task<ProcessingOutcome> DeclineAsync(
        ClaimedProviderEvent claim,
        PaymentNotification.Declined declined,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var payment = new PaymentConfirmation(claim.ProviderId, declined.OrderId, declined.Amount, declined.Item);
        var confirmed = await unitOfWork.TryExecuteAsync<SettlementStep>(
            token => RejectAsync(claim, declined.CheckoutId, payment, lease, token),
            cancellationToken
        );

        var continued = await ContinueAsync(claim, lease, confirmed, DeclineOrderAsync, cancellationToken);

        return continued;
    }

    private async Task<ProcessingOutcome> ContinueAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        TransactionOutcome<SettlementStep> first,
        Func<ClaimedProviderEvent, Checkout, LeaseId, CancellationToken, Task<TransactionStep<SettlementStep>>> second,
        CancellationToken cancellationToken
    )
    {
        if (first is TransactionOutcome<SettlementStep>.Committed { Value: SettlementStep.Confirmed confirmed })
        {
            var settled = await unitOfWork.TryExecuteAsync<SettlementStep>(
                token => second(claim, confirmed.Checkout, lease, token),
                cancellationToken
            );

            var ended = await CompleteAsync(claim, lease, settled, cancellationToken);

            return ended;
        }

        var completed = await CompleteAsync(claim, lease, first, cancellationToken);

        return completed;
    }

    private async Task<ProcessingOutcome> CompleteAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        TransactionOutcome<SettlementStep> outcome,
        CancellationToken cancellationToken
    )
    {
        if (outcome is TransactionOutcome<SettlementStep>.Committed)
            return new ProcessingOutcome.Settled();

        if (outcome is TransactionOutcome<SettlementStep>.Refused)
            return new ProcessingOutcome.Released();

        if (outcome is TransactionOutcome<SettlementStep>.Duplicated)
        {
            var aside = await unitOfWork.TryExecuteAsync<SettlementStep>(
                token => SetAsideAsync(claim, lease, ReviewReason.ProviderOrderConflict, token),
                cancellationToken
            );

            var reviewed = await CompleteAsync(claim, lease, aside, cancellationToken);

            return reviewed;
        }

        var retried = await RetryAsync(claim, lease, cancellationToken);

        return retried;
    }

    private async Task<TransactionStep<SettlementStep>> ConfirmAsync(
        ClaimedProviderEvent claim,
        CheckoutId id,
        PaymentConfirmation payment,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var checkout = await checkouts.LoadAsync(id, cancellationToken);
        if (checkout is null)
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.UnknownCheckout, cancellationToken);

            return aside;
        }

        if (await ClaimedByAnotherAsync(payment, id, cancellationToken))
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.ProviderOrderConflict, cancellationToken);

            return aside;
        }

        var confirmation = checkout.ConfirmPayment(payment, clock.UtcNow);
        var step = confirmation switch
        {
            CheckoutPaymentResult.Completed or CheckoutPaymentResult.Repeated => Confirmed(checkout),
            CheckoutPaymentResult.Superseded =>
                await SetAsideAsync(claim, lease, ReviewReason.StaleAttempt, cancellationToken),
            CheckoutPaymentResult.AlreadyPaid =>
                await SetAsideAsync(claim, lease, ReviewReason.SecondPayment, cancellationToken),
            CheckoutPaymentResult.Mismatch =>
                await SetAsideAsync(claim, lease, ReviewReason.QuoteMismatch, cancellationToken)
        };

        return step;
    }

    private async Task<TransactionStep<SettlementStep>> RejectAsync(
        ClaimedProviderEvent claim,
        CheckoutId id,
        PaymentConfirmation payment,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var checkout = await checkouts.LoadAsync(id, cancellationToken);
        if (checkout is null)
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.UnknownCheckout, cancellationToken);

            return aside;
        }

        if (await ClaimedByAnotherAsync(payment, id, cancellationToken))
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.ProviderOrderConflict, cancellationToken);

            return aside;
        }

        var decline = checkout.Decline(payment, clock.UtcNow);
        var step = decline switch
        {
            CheckoutDeclineResult.Declined => Confirmed(checkout),
            CheckoutDeclineResult.Ignored =>
                await ResolveAsync(claim, lease, new EventResolution.Processed(), cancellationToken),
            CheckoutDeclineResult.Mismatch =>
                await SetAsideAsync(claim, lease, ReviewReason.QuoteMismatch, cancellationToken)
        };

        return step;
    }

    private async Task<bool> ClaimedByAnotherAsync(
        PaymentConfirmation payment,
        CheckoutId id,
        CancellationToken cancellationToken
    )
    {
        var holder = await orders.FindCheckoutAsync(payment.ProviderId, payment.OrderId, cancellationToken);

        return holder is { } other && other != id;
    }

    private async Task<TransactionStep<SettlementStep>> PayOrderAsync(
        ClaimedProviderEvent claim,
        Checkout checkout,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var order = await OpenOrderAsync(claim, checkout, cancellationToken);
        if (order.CheckoutId != checkout.Id)
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.ProviderOrderConflict, cancellationToken);

            return aside;
        }

        var now = clock.UtcNow;
        var reversals = await MatchReversalsAsync(claim.ProviderId, order, now, cancellationToken);
        if (reversals.IsEmpty)
            order.Pay(now);
        else
            await ApplyReversalsAsync(order, reversals, now, cancellationToken);

        var resolved = await ResolveAsync(claim, lease, new EventResolution.Processed(), cancellationToken);

        return resolved;
    }

    private async Task<TransactionStep<SettlementStep>> DeclineOrderAsync(
        ClaimedProviderEvent claim,
        Checkout checkout,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var order = await OpenOrderAsync(claim, checkout, cancellationToken);
        if (order.CheckoutId != checkout.Id)
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.ProviderOrderConflict, cancellationToken);

            return aside;
        }

        var now = clock.UtcNow;
        order.Decline(now);
        var reversals = await MatchReversalsAsync(claim.ProviderId, order, now, cancellationToken);
        if (reversals.IsNotEmpty)
            await ApplyReversalsAsync(order, reversals, now, cancellationToken);

        var resolved = await ResolveAsync(claim, lease, new EventResolution.Processed(), cancellationToken);

        return resolved;
    }

    private async Task<IReadOnlyList<RecordedReversal>> MatchReversalsAsync(
        ProviderId provider,
        Order order,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var recorded = await events.FindOpenReversalsAsync(provider, order.ProviderOrderId, cancellationToken);
        var elsewhere = recorded
            .Where(reversal => reversal.Notification.CheckoutId is { } linked && linked != order.CheckoutId)
            .ToArray();
        var ofAnotherAmount = recorded
            .Except(elsewhere)
            .Where(reversal => reversal.Notification.Amount != order.Price)
            .ToArray();
        await SetReversalsAsideAsync(provider, elsewhere, ReviewReason.ProviderOrderConflict, now, cancellationToken);
        await SetReversalsAsideAsync(provider, ofAnotherAmount, ReviewReason.QuoteMismatch, now, cancellationToken);

        return recorded
            .Except(elsewhere)
            .Except(ofAnotherAmount)
            .ToArray();
    }

    private async Task SetReversalsAsideAsync(
        ProviderId provider,
        IReadOnlyList<RecordedReversal> reversals,
        ReviewReason reason,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (reversals.IsEmpty)
            return;

        foreach (var reversal in reversals)
            LogSetAside(provider, reversal.Id, reason);

        var ids = reversals
            .Select(reversal => reversal.Id)
            .ToArray();
        await events.ResolveReversalsAsync(ids, EventResolution.SetAside.Create(reason), now, cancellationToken);
    }

    private async Task ApplyReversalsAsync(
        Order order,
        IReadOnlyList<RecordedReversal> reversals,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        order.Reverse(order.Price, reversals[0].Notification.Reason, now);
        var ids = reversals
            .Select(reversal => reversal.Id)
            .ToArray();
        await events.ResolveReversalsAsync(ids, new EventResolution.Processed(), now, cancellationToken);
    }

    private async Task<Order> OpenOrderAsync(
        ClaimedProviderEvent claim,
        Checkout checkout,
        CancellationToken cancellationToken
    )
    {
        var orderId = claim.Notification.OrderId;
        await orders.LockAsync(claim.ProviderId, orderId, cancellationToken);
        var existing = await orders.LoadAsync(claim.ProviderId, orderId, cancellationToken);
        if (existing is not null)
            return existing;

        var order = Order.Open(new OrderId(clock.NewGuid()), checkout, orderId, clock.UtcNow);
        orders.Add(order);

        return order;
    }

    private async Task<ProcessingOutcome> ReverseAsync(
        ClaimedProviderEvent claim,
        PaymentNotification.Reversed reversed,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var settled = await unitOfWork.TryExecuteAsync<SettlementStep>(
            token => ReverseOrderAsync(claim, reversed, lease, token),
            cancellationToken
        );

        var completed = await CompleteAsync(claim, lease, settled, cancellationToken);

        return completed;
    }

    private async Task<TransactionStep<SettlementStep>> ReverseOrderAsync(
        ClaimedProviderEvent claim,
        PaymentNotification.Reversed reversed,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        await orders.LockAsync(claim.ProviderId, reversed.OrderId, cancellationToken);
        var order = await orders.LoadAsync(claim.ProviderId, reversed.OrderId, cancellationToken);
        if (order is null)
        {
            LogHeld(claim.ProviderId, claim.Id);

            var resolved = await ResolveAsync(claim, lease, new EventResolution.Held(), cancellationToken);

            return resolved;
        }

        if (reversed.CheckoutId is { } linked && linked != order.CheckoutId)
        {
            var aside = await SetAsideAsync(claim, lease, ReviewReason.ProviderOrderConflict, cancellationToken);

            return aside;
        }

        var reversal = order.Reverse(reversed.Amount, reversed.Reason, clock.UtcNow);
        var step = reversal switch
        {
            OrderReversalResult.Applied or OrderReversalResult.AlreadyReversed =>
                await ResolveAsync(claim, lease, new EventResolution.Processed(), cancellationToken),
            OrderReversalResult.AmountMismatch =>
                await SetAsideAsync(claim, lease, ReviewReason.QuoteMismatch, cancellationToken)
        };

        return step;
    }

    private Task<TransactionStep<SettlementStep>> SetAsideAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        ReviewReason reason,
        CancellationToken cancellationToken
    )
    {
        LogSetAside(claim.ProviderId, claim.Id, reason);

        return ResolveAsync(claim, lease, EventResolution.SetAside.Create(reason), cancellationToken);
    }

    private async Task<TransactionStep<SettlementStep>> ResolveAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        EventResolution resolution,
        CancellationToken cancellationToken
    )
    {
        var owned = await events.ResolveAsync(claim.Id, lease, resolution, clock.UtcNow, cancellationToken);

        return owned
            ? TransactionStep<SettlementStep>.CommitStep.Create(new SettlementStep.Resolved())
            : TransactionStep<SettlementStep>.RollbackStep.Create(new SettlementStep.LeaseLost());
    }

    private static TransactionStep<SettlementStep> Confirmed(Checkout checkout) =>
        TransactionStep<SettlementStep>.CommitStep.Create(SettlementStep.Confirmed.Create(checkout));

    private async Task<ProcessingOutcome> RetryAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        try
        {
            if (claim.Attempts + 1 < AttemptLimit)
            {
                await RescheduleAsync(claim, lease, cancellationToken);

                return new ProcessingOutcome.Deferred();
            }

            var outcome = await GiveUpAsync(claim, lease, cancellationToken);

            return outcome;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogRescheduleFailed(claim.ProviderId, claim.Id, exception.GetType().Name);

            return new ProcessingOutcome.Deferred();
        }
    }

    private async Task RescheduleAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var doublings = Math.Min(claim.Attempts, DoublingLimit);
        var delay = TimeSpan.FromTicks(Math.Min(FirstDelay.Ticks << doublings, LongestDelay.Ticks));
        await unitOfWork.ExecuteAsync(
            async token =>
            {
                await events.RescheduleAsync(claim.Id, lease, clock.UtcNow + delay, token);

                return claim.Id;
            },
            cancellationToken
        );
    }

    private async Task<ProcessingOutcome> GiveUpAsync(
        ClaimedProviderEvent claim,
        LeaseId lease,
        CancellationToken cancellationToken
    )
    {
        var settled = await unitOfWork.TryExecuteAsync<SettlementStep>(
            token => ResolveAsync(claim, lease, EventResolution.SetAside.Create(ReviewReason.RetriesExhausted), token),
            cancellationToken
        );
        if (settled is not TransactionOutcome<SettlementStep>.Committed)
            return new ProcessingOutcome.Deferred();

        LogExhausted(claim.ProviderId, claim.Id, ReviewReason.RetriesExhausted);

        return new ProcessingOutcome.Settled();
    }

    [LoggerMessage(
        LogLevel.Warning,
        "Event {StoredEventId} of provider {Provider} failed with {ErrorType} and will retry"
    )]
    private partial void LogFailed(ProviderId provider, EventId storedEventId, string errorType);

    [LoggerMessage(LogLevel.Warning, "A stored event of provider {Provider} was left to the retries: {ErrorType}")]
    private partial void LogPostponed(ProviderId provider, string errorType);

    [LoggerMessage(LogLevel.Warning, "Event {StoredEventId} of provider {Provider} was not rescheduled: {ErrorType}")]
    private partial void LogRescheduleFailed(ProviderId provider, EventId storedEventId, string errorType);

    [LoggerMessage(LogLevel.Warning, "Event {StoredEventId} of provider {Provider} requires review: {Reason}")]
    private partial void LogSetAside(ProviderId provider, EventId storedEventId, ReviewReason reason);

    [LoggerMessage(LogLevel.Error, "Event {StoredEventId} of provider {Provider} requires review: {Reason}")]
    private partial void LogExhausted(ProviderId provider, EventId storedEventId, ReviewReason reason);

    [LoggerMessage(LogLevel.Error, "Event {StoredEventId} requires review: {Reason}")]
    private partial void LogUnreadable(EventId storedEventId, ReviewReason reason);

    [LoggerMessage(LogLevel.Warning, "Event {StoredEventId} requires review: {Reason}")]
    private partial void LogExpired(EventId storedEventId, ReviewReason reason);

    [LoggerMessage(LogLevel.Information, "Reversal {StoredEventId} of provider {Provider} waits for its payment")]
    private partial void LogHeld(ProviderId provider, EventId storedEventId);
}
