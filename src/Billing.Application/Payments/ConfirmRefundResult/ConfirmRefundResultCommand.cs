using Billing.Application.Payments.RefundChecks;
using Billing.Domain;
using Billing.Domain.Orders;
using Mediator;

namespace Billing.Application.Payments.ConfirmRefundResult;

public sealed record ConfirmRefundResultCommand(
    RefundAttemptReference Attempt,
    string ProviderConfirmationId,
    string Reason,
    WriteOperator Operator
) : ICommand<Result<Unit>>
{
    public override string ToString() => nameof(ConfirmRefundResultCommand);

    internal static bool IsValidId(string? id) =>
        id is { Length: > 0 and <= ProviderEventId.MaximumLength }
        && char.IsAsciiLetterOrDigit(id[0])
        && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');
}

internal sealed class ConfirmRefundResultCommandHandler(RequestedRefundCheck checks)
    : ICommandHandler<ConfirmRefundResultCommand, Result<Unit>>
{
    public ValueTask<Result<Unit>> Handle(ConfirmRefundResultCommand command, CancellationToken cancellationToken)
    {
        if (!ConfirmRefundResultCommand.IsValidId(command.ProviderConfirmationId)
            || !ManualRefundReason.TryCreate(command.Reason, out var reason))
            return ValueTask.FromResult<Result<Unit>>(Failure.Invalid.ValidationFailed());

        var proof = new RequestedConfirmation(new ProviderEventId(command.ProviderConfirmationId), reason!);

        return checks.RunAsync(command.Attempt, command.Operator, proof, cancellationToken);
    }
}
