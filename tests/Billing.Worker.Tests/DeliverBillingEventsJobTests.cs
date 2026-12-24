using Billing.Worker.Jobs;
using Billing.Worker.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Quartz;
using Serilog.Events;

namespace Billing.Worker.Tests;

public sealed class DeliverBillingEventsJobTests
{
    private const string Method = "/elwark.billing.maintenance.v1.BillingMaintenanceService/DeliverBillingEvents";

    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Execute_Scheduled_CallsDeliverBillingEventsWithADeadline()
    {
        var service = new FakeMaintenanceService();
        var clock = new FakeTimeProvider();
        await using var services = new WorkerServices().With(service).WithClock(clock).Build();
        var job = services.GetRequiredService<DeliverBillingEventsJob>();

        await job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken);

        var call = Assert.Single(service.Calls);
        Assert.Equal(Method, call.Method);
        Assert.IsType<Empty>(call.Request);
        Assert.Equal(clock.GetUtcNow().UtcDateTime + MaintenanceJob.CallDeadline, call.Options.Deadline);
    }

    [Fact]
    public async Task Execute_EventsDelivered_LogsBothCounts()
    {
        var service = new FakeMaintenanceService { DeliveredCount = 3, RetryScheduledCount = 2 };
        var worker = new WorkerServices().With(service);
        await using var services = worker.Build();
        var job = services.GetRequiredService<DeliverBillingEventsJob>();

        await job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken);

        var entry = Assert.Single(worker.Log.Events, candidate => candidate.Level == LogEventLevel.Information);
        Assert.Equal("Delivered 3 billing events, scheduled 2 retries.", entry.RenderMessage());
    }

    [Fact]
    public async Task Schedule_Registration_RunsOneNonConcurrentJobEveryThirtySecondsByDefault()
    {
        await using var services = new WorkerServices().Build();
        var factory = services.GetRequiredService<ISchedulerFactory>();
        var scheduler = await factory.GetScheduler(TestContext.Current.CancellationToken);
        var key = new JobKey(nameof(DeliverBillingEventsJob));

        var job = await scheduler.GetJobDetail(key, TestContext.Current.CancellationToken);

        var triggers = await scheduler.GetTriggersOfJob(key, TestContext.Current.CancellationToken);
        Assert.True(job!.ConcurrentExecutionDisallowed);
        var trigger = Assert.IsAssignableFrom<ISimpleTrigger>(Assert.Single(triggers));
        Assert.Equal(DefaultInterval, trigger.RepeatInterval);
        await scheduler.Shutdown(cancellationToken: TestContext.Current.CancellationToken);
    }
}
