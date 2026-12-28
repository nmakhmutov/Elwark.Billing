using Billing.Domain.Orders;
using FluentValidation;

namespace Billing.Application.Payments.ConfirmRefundResult;

public sealed class ConfirmRefundResultCommandValidator : AbstractValidator<ConfirmRefundResultCommand>
{
    public ConfirmRefundResultCommandValidator()
    {
        RuleFor(command => command.ProviderConfirmationId)
            .Must(ConfirmRefundResultCommand.IsValidId)
            .WithErrorCode("invalid_confirmation_id")
            .OverridePropertyName("provider_confirmation_id");
        RuleFor(command => command.Reason)
            .Must(reason => ManualRefundReason.TryCreate(reason, out _))
            .WithErrorCode("invalid_reason")
            .OverridePropertyName("reason");
    }
}
