using Billing.Application.Orders;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Payments.RefundOrder;

public sealed record RefundOrderCommand(OrderId OrderId) : ICommand<Result<Unit>>;

internal sealed partial class RefundOrderCommandHandler(
    IOrderRepository orders,
    IEnumerable<IPaymentRefunds> adapters,
    ProviderEventProcessor processor,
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
            token => MarkAsync(command.OrderId, token),
            cancellationToken
        );
        if (marked is not TransactionOutcome<RefundStep>.Committed { Value: RefundStep.Send send })
            return marked is TransactionOutcome<RefundStep>.Refused { Value: RefundStep.Refuse refuse }
                ? refuse.Failure
                : new Failure.ConcurrentUpdate();

        var answer = await AskAsync(send.Adapter, send.Request, cancellationToken);
        var refunded = answer switch
        {
            ProviderRefundResult.Accepted { Notification: { } notification } =>
                await processor.AcceptAsync(send.Adapter.Id, notification, cancellationToken),
            ProviderRefundResult.Accepted => new Success<Unit>(Unit.Value),
            ProviderRefundResult.Rejected => await WithdrawAsync(command.OrderId, cancellationToken),
            ProviderRefundResult.Uncertain => new Failure.ProviderUnavailable()
        };

        return refunded;
    }

    private async Task<TransactionStep<RefundStep>> MarkAsync(OrderId id, CancellationToken cancellationToken)
    {
        var order = await orders.LoadAsync(id, cancellationToken);
        if (order is null)
            return Refused(new Failure.OrderNotFound());

        var adapter = adapters.SingleOrDefault(candidate => candidate.Id == order.ProviderId);
        if (adapter is null)
            return Refused(new Failure.ProviderUnavailable());

        var requested = order.RequestRefund(adapter.IsRefundIdempotent, clock.UtcNow);
        var request = new ProviderRefundRequest(order.Id, order.CheckoutId, order.ProviderOrderId, order.Price);
        var step = requested switch
        {
            OrderRefundResult.Requested =>
                TransactionStep<RefundStep>.CommitStep.Create(RefundStep.Send.Create(adapter, request)),
            OrderRefundResult.Outstanding => Refused(new Failure.RefundPending()),
            OrderRefundResult.NotPaid => Refused(new Failure.OrderNotPaid()),
            OrderRefundResult.AlreadyReversed => Refused(new Failure.OrderReversed())
        };

        return step;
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

    private async Task<Result<Unit>> WithdrawAsync(OrderId id, CancellationToken cancellationToken)
    {
        var withdrawn = await unitOfWork.ExecuteAsync<RefundStep>(
            async token =>
            {
                var order = await orders.LoadAsync(id, token);
                order?.WithdrawRefund(clock.UtcNow);

                return new RefundStep.Withdrawn();
            },
            cancellationToken
        );

        return withdrawn is TransactionOutcome<RefundStep>.Committed
            ? new Failure.RefundRejected()
            : new Failure.ConcurrentUpdate();
    }

    private static TransactionStep<RefundStep> Refused(Failure failure) =>
        TransactionStep<RefundStep>.RollbackStep.Create(RefundStep.Refuse.Create(failure));

    [LoggerMessage(LogLevel.Warning, "Provider {Provider} gave no certain answer for {OrderId}: {ErrorType}")]
    private partial void LogProviderFailure(ProviderId provider, OrderId orderId, string errorType);
}
