using Billing.Worker.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Quartz;

namespace Billing.Worker.Tests;

public sealed class SchedulerStartedHealthCheckTests
{
    [Fact]
    public async Task CheckHealth_SchedulerNotStarted_ReturnsUnhealthy()
    {
        await using var services = Services();
        var check = new SchedulerStartedHealthCheck(services.GetRequiredService<ISchedulerFactory>());

        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddQuartz(quartz =>
        {
            quartz.ConfigureScheduler(scheduler => scheduler.InstanceName = $"health-{Guid.NewGuid():N}");
            quartz.UseInMemoryStore();
        });

        return services.BuildServiceProvider();
    }
}
