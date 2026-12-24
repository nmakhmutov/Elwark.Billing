using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace Billing.Worker.Jobs;

internal sealed partial class DeliverBillingEventsJob(
    BillingMaintenanceService.BillingMaintenanceServiceClient client,
    TimeProvider clock,
    IHostApplicationLifetime lifetime,
    ILogger<DeliverBillingEventsJob> logger
) : MaintenanceJob(clock, lifetime, logger)
{
    protected override async Task CallAsync(CallOptions options)
    {
        var response = await client.DeliverBillingEventsAsync(new Empty(), options);
        if (response.DeliveredCount > 0 || response.RetryScheduledCount > 0)
            LogDelivered(response.DeliveredCount, response.RetryScheduledCount);
    }

    [LoggerMessage(
        LogLevel.Information,
        "Delivered {DeliveredCount} billing events, scheduled {RetryScheduledCount} retries."
    )]
    private partial void LogDelivered(long deliveredCount, long retryScheduledCount);
}
