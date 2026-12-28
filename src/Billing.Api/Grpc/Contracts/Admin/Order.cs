using Billing.Application.Orders;
using Billing.Domain.Orders;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class Order
{
    internal static Order From(OrderDetails order)
    {
        var message = new Order
        {
            OrderId = Billing.V1.OrderId.From(order.Id),
            Sku = SkuId.From(order.Sku),
            AmountMinor = order.Price.MinorUnits,
            Currency = order.Price.Currency.Value,
            Status = ToWire(order.Status),
            Attributes =
            {
                order.Attributes.Items.Select(item => new Billing.V1.Attribute { Key = item.Key, Value = item.Value })
            },
            ProviderId = V1.ProviderId.From(order.ProviderId),
            ProviderItem = order.ProviderItem.Value,
            PriceId = V1.PriceId.From(order.PriceId)
        };
        if (order.AccountId is { } buyer)
            message.AccountId = AccountId.From(buyer);
        if (!order.ProviderOrderId.IsEmpty)
            message.ProviderOrderId = order.ProviderOrderId.Value;

        return message;
    }

    private static string ToWire(OrderStatus status) =>
        status switch
        {
            OrderStatus.Pending => "pending",
            OrderStatus.Paid => "paid",
            OrderStatus.Declined => "declined",
            OrderStatus.Reversed => "reversed",
            _ => throw new InvalidOperationException("The order status is unknown.")
        };
}
