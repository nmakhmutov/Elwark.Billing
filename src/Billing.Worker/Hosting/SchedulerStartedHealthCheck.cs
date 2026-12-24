using Microsoft.Extensions.Diagnostics.HealthChecks;
using Quartz;

namespace Billing.Worker.Hosting;

internal sealed class SchedulerStartedHealthCheck(ISchedulerFactory schedulers) : IHealthCheck
{
    public const string Name = "scheduler";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        var scheduler = await schedulers.GetScheduler(cancellationToken);

        var status = await scheduler.GetStatus(cancellationToken);

        return status is SchedulerStatus.Running
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The scheduler is not started.");
    }
}
