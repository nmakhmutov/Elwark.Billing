using Billing.Application.Orders;
using Billing.Application.Orders.GetOrder;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class GetOrderRequest
{
    internal GetOrderQuery ToQuery() =>
        new(Billing.V1.OrderId.ToDomain(OrderId));
}

public sealed partial class GetOrderResponse
{
    internal static GetOrderResponse From(OrderDetails order) =>
        new()
        {
            Order = V1.Order.From(order),
            PendingRefund = order.PendingRefund is { } refund ? RefundReview.From(refund) : null
        };
}
