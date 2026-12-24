namespace Billing.Application.Payments.ProcessProviderEvents;

public sealed record ProviderEventsRun(long Processed, long RetryScheduled);
