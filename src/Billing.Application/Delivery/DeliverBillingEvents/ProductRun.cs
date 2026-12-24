namespace Billing.Application.Delivery.DeliverBillingEvents;

internal sealed record ProductRun(long Delivered, long RetryScheduled, bool Conflicted);
