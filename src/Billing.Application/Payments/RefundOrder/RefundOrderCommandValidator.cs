using Billing.Domain.Orders;
using FluentValidation;

namespace Billing.Application.Payments.RefundOrder;

public sealed class RefundOrderCommandValidator : AbstractValidator<RefundOrderCommand>
{
    public RefundOrderCommandValidator() =>
        RuleFor(command => command.Reason)
            .Must(reason => ManualRefundReason.TryCreate(reason, out _))
            .WithErrorCode("invalid_reason")
            .OverridePropertyName("reason");
}
