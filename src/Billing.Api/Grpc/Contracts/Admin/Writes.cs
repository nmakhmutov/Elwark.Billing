using Billing.Application;
using Billing.Application.Catalog.DeleteOffer;
using Billing.Application.Catalog.DeletePrice;
using Billing.Application.Catalog.SetOffer;
using Billing.Application.Catalog.SetPrice;
using Billing.Application.Payments.ConfirmRefundResult;
using Billing.Application.Payments.RefundChecks;
using Billing.Application.Payments.RefundOrder;
using Billing.Application.Payments.RequestRefundCheck;
using Billing.Application.Payments.RetryReviewEvent;
using Billing.Application.Providers.SetProvider;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class SetOfferRequest
{
    internal SetOfferCommand ToCommand(WriteOperator writeOperator) =>
        Offer?.ToCommand(writeOperator) ?? throw "offer".ToInvalidArgument();
}

public sealed partial class DeleteOfferRequest
{
    internal DeleteOfferCommand ToCommand(WriteOperator writeOperator) =>
        new(Billing.V1.SkuId.ToDomain(Sku), writeOperator);
}

public sealed partial class SetPriceRequest
{
    internal SetPriceCommand ToCommand(WriteOperator writeOperator) =>
        Price?.ToCommand(writeOperator) ?? throw "price".ToInvalidArgument();
}

public sealed partial class DeletePriceRequest
{
    internal DeletePriceCommand ToCommand(WriteOperator writeOperator) =>
        new(V1.PriceId.ToDomain(PriceId), writeOperator);
}

public sealed partial class SetProviderRequest
{
    internal SetProviderCommand ToCommand(WriteOperator writeOperator) =>
        Provider?.ToCommand(writeOperator) ?? throw "provider".ToInvalidArgument();
}

public sealed partial class RetryReviewEventRequest
{
    internal RetryReviewEventCommand ToCommand(WriteOperator writeOperator) =>
        new(
            Common.V1.EventId.ToDomain(EventId),
            UpdatedAt.ToUpdatedAt() ?? throw "updated_at".ToInvalidArgument(),
            writeOperator
        );
}

public sealed partial class RefundOrderRequest
{
    internal RefundOrderCommand ToCommand(WriteOperator writeOperator) =>
        new(
            Billing.V1.OrderId.ToDomain(OrderId),
            Reason,
            writeOperator
        );
}

public sealed partial class RefundAttemptRef
{
    internal static RefundAttemptReference ToDomain(RefundAttemptRef? reference)
    {
        if (reference is not { Sequence: > 0 })
            throw "attempt".ToInvalidArgument();
        if (reference.UpdatedAt is null || reference.UpdatedAt.Nanos % 1000 != 0)
            throw "updated_at".ToInvalidArgument();

        return new RefundAttemptReference(
            Billing.V1.OrderId.ToDomain(reference.OrderId),
            reference.Sequence,
            reference.UpdatedAt.ToUpdatedAt() ?? throw "updated_at".ToInvalidArgument()
        );
    }
}

public sealed partial class RequestRefundCheckRequest
{
    internal RequestRefundCheckCommand ToCommand(WriteOperator writeOperator) =>
        new(RefundAttemptRef.ToDomain(Attempt), writeOperator);
}

public sealed partial class ConfirmRefundResultRequest
{
    internal ConfirmRefundResultCommand ToCommand(WriteOperator writeOperator) =>
        new(RefundAttemptRef.ToDomain(Attempt), ProviderConfirmationId, Reason, writeOperator);
}
