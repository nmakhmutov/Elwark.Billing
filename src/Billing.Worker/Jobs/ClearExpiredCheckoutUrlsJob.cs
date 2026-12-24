using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace Billing.Worker.Jobs;

internal sealed partial class ClearExpiredCheckoutUrlsJob(
    BillingMaintenanceService.BillingMaintenanceServiceClient client,
    TimeProvider clock,
    IHostApplicationLifetime lifetime,
    ILogger<ClearExpiredCheckoutUrlsJob> logger
) : MaintenanceJob(clock, lifetime, logger)
{
    protected override async Task CallAsync(CallOptions options)
    {
        var response = await client.ClearExpiredCheckoutUrlsAsync(new Empty(), options);
        if (response.ClearedCount > 0)
            LogCleared(response.ClearedCount);
    }

    [LoggerMessage(LogLevel.Information, "Cleared {ClearedCount} expired checkout URLs.")]
    private partial void LogCleared(long clearedCount);
}
