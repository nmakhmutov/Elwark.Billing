using System.Net;
using System.Net.Sockets;
using Billing.Worker.Jobs;
using Billing.Worker.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Quartz;
using Serilog.Events;

namespace Billing.Worker.Tests;

public sealed class ClearExpiredCheckoutUrlsJobTests
{
    private const string Method =
        "/elwark.billing.maintenance.v1.BillingMaintenanceService/ClearExpiredCheckoutUrls";

    private const string UnreachableEndpoint = "http://127.0.0.1:1";
    private const string UnreachableAddress = "127.0.0.1";
    private const string TokenHost = "identity.test";
    private const string PrivateDetail = "private-status-detail";
    private static readonly TimeSpan SchedulerPatience = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ShortDeadline = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task Execute_Scheduled_CallsClearExpiredCheckoutUrlsWithADeadline()
    {
        var service = new FakeMaintenanceService();
        var clock = new FakeTimeProvider();
        await using var services = new WorkerServices().With(service).WithClock(clock).Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken);

        var call = Assert.Single(service.Calls);
        Assert.Equal(Method, call.Method);
        Assert.IsType<Empty>(call.Request);
        Assert.Equal(clock.GetUtcNow().UtcDateTime + MaintenanceJob.CallDeadline, call.Options.Deadline);
    }

    [Fact]
    public async Task Execute_RpcFails_LogsJobAndStatusWithoutDetails()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.PermissionDenied);
        var worker = new WorkerServices().With(service);
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        var entry = Assert.Single(worker.Log.Events, candidate => candidate.Level == LogEventLevel.Warning);
        Assert.Equal(
            "\"ClearExpiredCheckoutUrlsJob\" failed with status PermissionDenied caused by \"RpcException\".",
            entry.RenderMessage()
        );
        Assert.Null(entry.Exception);
        Assert.DoesNotContain(PrivateDetail, worker.Log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_TokenEndpointRejects_LogsTheCauseWithoutSecrets()
    {
        var endpoint = new TokenEndpointHandler
        {
            Status = HttpStatusCode.Unauthorized,
            RawBody = "private-response-body"
        };
        using var api = new TcpListener(IPAddress.Loopback, 0);
        api.Start();
        var worker = new WorkerServices()
            .With(WorkerServices.MaintenanceEndpointKey, $"http://{api.LocalEndpoint}")
            .WithTokenEndpoint(endpoint)
            .WithClock(new ImmediateTimeProvider());
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        var entry = Assert.Single(worker.Log.Events, candidate => candidate.Level == LogEventLevel.Warning);
        Assert.Contains("HttpRequestException", entry.RenderMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(WorkerServices.ClientSecret, worker.Log.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("private-response-body", worker.Log.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(TokenHost, worker.Log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_TokenEndpointAnswersWithAnError_DoesNotRetry()
    {
        var endpoint = new TokenEndpointHandler { Status = HttpStatusCode.ServiceUnavailable };
        using var api = new TcpListener(IPAddress.Loopback, 0);
        api.Start();
        var worker = new WorkerServices()
            .With(WorkerServices.MaintenanceEndpointKey, $"http://{api.LocalEndpoint}")
            .WithTokenEndpoint(endpoint)
            .WithClock(new ImmediateTimeProvider());
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        Assert.Equal(1, endpoint.Requests);
    }

    [Fact]
    public async Task Execute_ApiUnreachable_LogsUnavailableWithoutAddressOrToken()
    {
        var worker = new WorkerServices()
            .With(WorkerServices.MaintenanceEndpointKey, UnreachableEndpoint)
            .WithTokenEndpoint(new TokenEndpointHandler())
            .WithClock(new ImmediateTimeProvider());
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        var entry = Assert.Single(worker.Log.Events, candidate => candidate.Level == LogEventLevel.Warning);
        Assert.Contains("status Unavailable", entry.RenderMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(UnreachableAddress, worker.Log.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(TokenEndpointHandler.AccessToken, worker.Log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_HostStopping_EndsWithoutAWarning()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.Cancelled);
        var worker = new WorkerServices().With(service);
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();
        services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>().StopApplication();

        await job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken);

        Assert.DoesNotContain(worker.Log.Events, entry => entry.Level >= LogEventLevel.Warning);
    }

    [Fact]
    public async Task Execute_ApiSilentPastTheDeadline_LogsTheRunAsTimedOut()
    {
        using var api = new TcpListener(IPAddress.Loopback, 0);
        api.Start();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow - MaintenanceJob.CallDeadline + ShortDeadline);
        var worker = new WorkerServices()
            .With(WorkerServices.MaintenanceEndpointKey, $"http://{api.LocalEndpoint}")
            .WithTokenEndpoint(new TokenEndpointHandler())
            .WithClock(clock);
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        var entry = Assert.Single(worker.Log.Events, candidate => candidate.Level == LogEventLevel.Warning);
        Assert.Contains("failed with a timeout", entry.RenderMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_HostStoppingWhileTheApiIsSilent_EndsWithoutAWarning()
    {
        using var api = new TcpListener(IPAddress.Loopback, 0);
        api.Start();
        var worker = new WorkerServices()
            .With(WorkerServices.MaintenanceEndpointKey, $"http://{api.LocalEndpoint}")
            .WithTokenEndpoint(new TokenEndpointHandler());
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();
        var run = job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask();
        using var connection = await api.AcceptTcpClientAsync(TestContext.Current.CancellationToken);

        services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>().StopApplication();
        await run;

        Assert.DoesNotContain(worker.Log.Events, entry => entry.Level >= LogEventLevel.Warning);
    }

    [Fact]
    public async Task Execute_UnavailableOnce_RetriesAfterTheFirstDelay()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.Unavailable);
        var clock = new ImmediateTimeProvider();
        await using var services = new WorkerServices().With(service).WithClock(clock).Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken);

        Assert.Equal(2, service.Calls.Count);
        Assert.Equal([MaintenanceJob.RetryDelays[0]], clock.Delays);
    }

    [Fact]
    public async Task Execute_UnavailableEveryTime_GivesUpAfterTheGrowingDelays()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.Unavailable);
        service.Failures.Enqueue(StatusCode.Unavailable);
        service.Failures.Enqueue(StatusCode.Unavailable);
        var clock = new ImmediateTimeProvider();
        await using var services = new WorkerServices().With(service).WithClock(clock).Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        Assert.Equal(3, service.Calls.Count);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], clock.Delays);
    }

    [Fact]
    public async Task Execute_PermissionDenied_DoesNotRetry()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.PermissionDenied);
        await using var services = new WorkerServices().With(service).Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        Assert.Single(service.Calls);
    }

    [Fact]
    public async Task Execute_DeadlineTooCloseForTheDelay_DoesNotRetry()
    {
        var clock = new FakeTimeProvider();
        var service = new FakeMaintenanceService
        {
            Called = () => clock.Advance(MaintenanceJob.CallDeadline - TimeSpan.FromSeconds(1))
        };
        service.Failures.Enqueue(StatusCode.Unavailable);
        await using var services = new WorkerServices().With(service).WithClock(clock).Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();

        await Assert.ThrowsAsync<JobExecutionException>(() =>
            job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask()
        );

        Assert.Single(service.Calls);
    }

    [Fact]
    public async Task Execute_HostStoppingDuringTheRetryDelay_EndsWithoutAnotherCall()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.Unavailable);
        var worker = new WorkerServices().With(service).WithClock(new FakeTimeProvider());
        await using var services = worker.Build();
        var job = services.GetRequiredService<ClearExpiredCheckoutUrlsJob>();
        var run = job.Execute(FakeJobExecutionContext.Create(), TestContext.Current.CancellationToken).AsTask();

        services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>().StopApplication();
        await run;

        Assert.Single(service.Calls);
        Assert.DoesNotContain(worker.Log.Events, entry => entry.Level >= LogEventLevel.Warning);
    }

    [Fact]
    public async Task Schedule_FailedRun_RunsAgain()
    {
        var service = new FakeMaintenanceService();
        service.Failures.Enqueue(StatusCode.PermissionDenied);
        var worker = new WorkerServices()
            .With(WorkerServices.IntervalKey, "00:00:01")
            .With(service);
        await using var services = worker.Build();
        var factory = services.GetRequiredService<ISchedulerFactory>();
        var scheduler = await factory.GetScheduler(TestContext.Current.CancellationToken);

        await scheduler.Start(TestContext.Current.CancellationToken);

        await service.SecondCall.Task.WaitAsync(SchedulerPatience, TestContext.Current.CancellationToken);
        await scheduler.Shutdown(true, TestContext.Current.CancellationToken);
        Assert.Contains(worker.Log.Events, entry => entry.Level == LogEventLevel.Warning);
    }

    [Fact]
    public async Task Schedule_Registration_RunsOneNonConcurrentJobAtTheConfiguredInterval()
    {
        var interval = TimeSpan.FromMinutes(7);
        await using var services = new WorkerServices()
            .With(WorkerServices.IntervalKey, interval.ToString())
            .Build();
        var factory = services.GetRequiredService<ISchedulerFactory>();
        var scheduler = await factory.GetScheduler(TestContext.Current.CancellationToken);
        var key = new JobKey(nameof(ClearExpiredCheckoutUrlsJob));

        var job = await scheduler.GetJobDetail(key, TestContext.Current.CancellationToken);

        var triggers = await scheduler.GetTriggersOfJob(key, TestContext.Current.CancellationToken);
        Assert.True(job!.ConcurrentExecutionDisallowed);
        Assert.Equal(interval, Assert.IsAssignableFrom<ISimpleTrigger>(Assert.Single(triggers)).RepeatInterval);
        await scheduler.Shutdown(cancellationToken: TestContext.Current.CancellationToken);
    }
}
