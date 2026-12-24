using Billing.Application.Orders;
using Billing.Application.Payments;
using Elwark.Contracts.Common.V1;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class PaymentEvent
{
    internal static PaymentEvent From(PaymentEventDetails details, DomainOrderId order) =>
        new()
        {
            EventId = Common.V1.EventId.From(details.Id),
            OrderId = Billing.V1.OrderId.From(order),
            Status = ToWire(details.Status)
        };

    private static string ToWire(ProviderEventStatus status) =>
        status switch
        {
            ProviderEventStatus.Pending => "pending",
            ProviderEventStatus.Processed => "processed",
            ProviderEventStatus.Held => "held",
            ProviderEventStatus.Review => "review",
            _ => throw new InvalidOperationException("The event status is unknown.")
        };
}
