using Billing.Application.Catalog.DeleteOffer;
using Billing.Application.Catalog.DeletePrice;
using Billing.Application.Catalog.SetOffer;
using Billing.Application.Catalog.SetPrice;
using Billing.Application.Payments.RefundOrder;
using Billing.Application.Payments.RetryReviewEvent;
using Billing.Application.Providers.SetProvider;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class SetOfferRequest
{
    internal SetOfferCommand ToCommand() =>
        Offer?.ToCommand() ?? throw "offer".ToInvalidArgument();
}

public sealed partial class DeleteOfferRequest
{
    internal DeleteOfferCommand ToCommand() =>
        new(Billing.V1.SkuId.ToDomain(Sku));
}

public sealed partial class SetPriceRequest
{
    internal SetPriceCommand ToCommand() =>
        Price?.ToCommand() ?? throw "price".ToInvalidArgument();
}

public sealed partial class DeletePriceRequest
{
    internal DeletePriceCommand ToCommand() =>
        new(V1.PriceId.ToDomain(PriceId));
}

public sealed partial class SetProviderRequest
{
    internal SetProviderCommand ToCommand() =>
        Provider?.ToCommand() ?? throw "provider".ToInvalidArgument();
}

public sealed partial class RetryReviewEventRequest
{
    internal RetryReviewEventCommand ToCommand() =>
        new(
            Common.V1.EventId.ToDomain(EventId),
            UpdatedAt.ToUpdatedAt() ?? throw "updated_at".ToInvalidArgument()
        );
}

public sealed partial class RefundOrderRequest
{
    internal RefundOrderCommand ToCommand() =>
        new(Billing.V1.OrderId.ToDomain(OrderId));
}
