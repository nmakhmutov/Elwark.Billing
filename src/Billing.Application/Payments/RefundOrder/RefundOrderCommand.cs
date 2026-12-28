using Billing.Application.Orders;
using Billing.Application.Payments.RefundChecks;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Payments.RefundOrder;

public sealed record RefundOrderCommand(OrderId OrderId, string Reason, WriteOperator Operator)
    : ICommand<Result<Unit>>
{
    public override string ToString() => nameof(RefundOrderCommand);
}

internal sealed partial class RefundOrderCommandHandler(
    IOrderRepository orders,
    IEnumerable<IPaymentRefunds> adapters,
    ProviderEventProcessor processor,
    RefundEvidenceRecorder evidence,
    IProviderEventRepository events,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<RefundOrderCommandHandler> logger
) : ICommandHandler<RefundOrderCommand, Result<Unit>>
{
    internal static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(10);

    public async ValueTask<Result<Unit>> Handle(
        RefundOrderCommand command,
        CancellationToken cancellationToken
    )
    {
        var marked = await unitOfWork.TryExecuteAsync<RefundStep>(
            token => MarkAsync(command, token),
            cancellationToken
        );
        if (marked is not TransactionOutcome<RefundStep>.Committed { Value: RefundStep.Send send })
            return marked is TransactionOutcome<RefundStep>.Refused { Value: RefundStep.Refuse refuse }
                ? refuse.Failure
                : new Failure.ConcurrentUpdate();

        var answer = await AskAsync(send.Adapter, send.Request, cancellationToken);
        if (answer is ProviderRefundResult.Uncertain)
            return new Failure.ProviderUnavailable();

        ProviderRefundObservation observation = answer switch
        {
            ProviderRefundResult.Accepted { Evidence: { } proof } => proof,
            ProviderRefundResult.Accepted => new ProviderRefundObservation.Pending(),
            ProviderRefundResult.Rejected rejected => rejected.Evidence,
            _ => new ProviderRefundObservation.Unavailable()
        };
        var recorded = await evidence.RecordAsync(send.Adapter.Id, send.Request, observation, null, cancellationToken);
        if (recorded == RefundDecision.Queued && observation is ProviderRefundObservation.Confirmed confirmed)
            await processor.AttemptAsync(send.Adapter.Id, confirmed.EventId, cancellationToken);

        return recorded switch
        {
            RefundDecision.Rejected => new Failure.RefundRejected(),
            RefundDecision.Conflict => new Failure.ConcurrentUpdate(),
            RefundDecision.Review => new Failure.RefundPending(),
            _ => new Success<Unit>(Unit.Value)
        };
    }

    private async Task<TransactionStep<RefundStep>> MarkAsync(
        RefundOrderCommand command,
        CancellationToken cancellationToken
    )
    {
        var order = await orders.LoadForRefundAsync(command.OrderId, cancellationToken);
        if (order is null)
            return Refused(new Failure.OrderNotFound());

        if (!ManualRefundReason.TryCreate(command.Reason, out var reason))
            return Refused(Failure.Invalid.ValidationFailed());

        var adapter = adapters.SingleOrDefault(candidate => candidate.Id == order.ProviderId);
        if (adapter is null)
            return Refused(new Failure.ProviderUnavailable());

        if (order.Status == OrderStatus.Paid
            && await events.HasUnsettledReversalAsync(order.ProviderId, order.ProviderOrderId, order.CheckoutId, cancellationToken))
            return Refused(new Failure.RefundPending());

        var now = clock.UtcNow;
        if (!command.Operator.CanWrite(now))
            return Refused(new Failure.RefundOperatorDenied());
        var previous = order.ManualRefundAttempts.MaxBy(attempt => attempt.Sequence);
        if (previous is { Outcome: ManualRefundOutcome.Rejected, ResolvedAt: { } resolved }
            && command.Operator.VerifiedAt <= resolved)
            return Refused(new Failure.RefundOperatorDenied());

        var requested = order.RequestRefund(now);
        if (requested is OrderRefundResult.Requested)
        {
            var sequence = order.RecordManualRefund(command.Operator.ActorId, reason!, now);
            var request = new ProviderRefundRequest(order.Id, sequence, order.CheckoutId, order.ProviderOrderId, order.Price);

            return TransactionStep<RefundStep>.CommitStep.Create(RefundStep.Send.Create(adapter, request));
        }

        return requested switch
        {
            OrderRefundResult.Outstanding => Refused(new Failure.RefundPending()),
            OrderRefundResult.NotPaid => Refused(new Failure.OrderNotPaid()),
            OrderRefundResult.AlreadyReversed => Refused(new Failure.OrderReversed()),
            _ => throw new InvalidOperationException()
        };
    }

    private async Task<ProviderRefundResult> AskAsync(
        IPaymentRefunds adapter,
        ProviderRefundRequest request,
        CancellationToken cancellationToken
    )
    {
        using var timeout = new CancellationTokenSource(ProviderTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var result = await adapter
                .RefundAsync(request, linked.Token)
                .WaitAsync(linked.Token);

            return result;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogProviderFailure(adapter.Id, request.OrderId, exception.GetType().Name);

            return new ProviderRefundResult.Uncertain();
        }
    }

    private static TransactionStep<RefundStep> Refused(Failure failure) =>
        TransactionStep<RefundStep>.RollbackStep.Create(RefundStep.Refuse.Create(failure));

    [LoggerMessage(LogLevel.Warning, "Provider {Provider} gave no certain answer for {OrderId}: {ErrorType}")]
    private partial void LogProviderFailure(ProviderId provider, OrderId orderId, string errorType);
}
