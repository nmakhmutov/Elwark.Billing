using Billing.Application.Payments.RefundChecks;
using Mediator;

namespace Billing.Application.Payments.RequestRefundCheck;

public sealed record RequestRefundCheckCommand(RefundAttemptReference Attempt, WriteOperator Operator)
    : ICommand<Result<Unit>>;

internal sealed class RequestRefundCheckCommandHandler(RequestedRefundCheck checks)
    : ICommandHandler<RequestRefundCheckCommand, Result<Unit>>
{
    public ValueTask<Result<Unit>> Handle(RequestRefundCheckCommand command, CancellationToken cancellationToken) =>
        checks.RunAsync(command.Attempt, command.Operator, null, cancellationToken);
}
