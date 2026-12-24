using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace Billing.Worker.Jobs;

internal sealed partial class ProcessProviderEventsJob(
    BillingMaintenanceService.BillingMaintenanceServiceClient client,
    TimeProvider clock,
    IHostApplicationLifetime lifetime,
    ILogger<ProcessProviderEventsJob> logger
) : MaintenanceJob(clock, lifetime, logger)
{
    protected override async Task CallAsync(CallOptions options)
    {
        var response = await client.ProcessProviderEventsAsync(new Empty(), options);
        if (response.ProcessedCount > 0 || response.RetryScheduledCount > 0)
            LogProcessed(response.ProcessedCount, response.RetryScheduledCount);
    }

    [LoggerMessage(
        LogLevel.Information,
        "Processed {ProcessedCount} provider events, scheduled {RetryScheduledCount} retries."
    )]
    private partial void LogProcessed(long processedCount, long retryScheduledCount);
}
