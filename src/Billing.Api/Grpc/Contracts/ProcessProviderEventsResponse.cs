using Billing.Application.Payments.ProcessProviderEvents;

namespace Elwark.Contracts.Billing.Maintenance.V1;

public sealed partial class ProcessProviderEventsResponse
{
    public static ProcessProviderEventsResponse From(ProviderEventsRun run) =>
        new() { ProcessedCount = run.Processed, RetryScheduledCount = run.RetryScheduled };
}
