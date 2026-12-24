using Billing.Application.Delivery.DeliverBillingEvents;

namespace Elwark.Contracts.Billing.Maintenance.V1;

public sealed partial class DeliverBillingEventsResponse
{
    public static DeliverBillingEventsResponse From(DeliveryRun run) =>
        new() { DeliveredCount = run.Delivered, RetryScheduledCount = run.RetryScheduled };
}
