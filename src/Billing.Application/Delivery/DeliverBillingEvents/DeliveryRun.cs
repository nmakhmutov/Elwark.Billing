namespace Billing.Application.Delivery.DeliverBillingEvents;

public sealed record DeliveryRun(long Delivered, long RetryScheduled);
