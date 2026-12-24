using Billing.Worker.Hosting;
using Billing.Worker.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;
using Serilog;
using Serilog.Events;

namespace Billing.Worker.Tests;

public sealed class LoggingTests
{
    private const string PrivateText = "private-exception-text";
    private const string SettingFailure = "Maintenance:Endpoint must be an HTTP(S) URI.";
    private static readonly TimeSpan SchedulerPatience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Log_EventWithException_KeepsLevelAndTemplateWithTheTypeOnly()
    {
        var worker = new WorkerServices();
        await using var services = worker.Build();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Billing.Worker.Probe");

        logger.LogError(new InvalidOperationException(PrivateText), "The probe failed.");

        var entry = Assert.Single(worker.Log.Events);
        Assert.Equal(LogEventLevel.Error, entry.Level);
        Assert.Equal("The probe failed.", entry.MessageTemplate.Text);
        Assert.Equal("\"InvalidOperationException\"", entry.Properties[SafeLogSink.ExceptionTypeProperty].ToString());
        Assert.Null(entry.Exception);
        Assert.DoesNotContain(PrivateText, worker.Log.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Caught exception: {ExceptionMessage}")]
    [InlineData("{Message} (scheduler: billing)")]
    [InlineData("Lock-free firing rounds are off: {Detail}")]
    [InlineData("Firing round takes a lock: {Reason}")]
    [InlineData("{ValidationMessage}")]
    public async Task Log_QuartzExceptionText_IsRedacted(string template)
    {
        var worker = new WorkerServices();
        await using var services = worker.Build();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Quartz.Core.ErrorLogger");

        logger.LogError(template, PrivateText);

        Assert.Single(worker.Log.Events);
        Assert.DoesNotContain(PrivateText, worker.Log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Schedule_JobCannotBeCreated_LogsTheFailureWithoutExceptionText()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var worker = new WorkerServices().With(new FakeMaintenanceService());
        await using var services = worker.Build();
        var factory = services.GetRequiredService<ISchedulerFactory>();
        var scheduler = await factory.GetScheduler(cancellationToken);
        await scheduler.Clear(cancellationToken);
        await scheduler.ScheduleJob(
            JobBuilder.Create<UncreatableJob>().Build(),
            TriggerBuilder.Create().StartNow().Build(),
            cancellationToken: cancellationToken
        );

        await scheduler.Start(cancellationToken);

        var entry = await worker.Log.FirstFailure.WaitAsync(SchedulerPatience, cancellationToken);
        await scheduler.Shutdown(true, cancellationToken);
        Assert.True(entry.Level >= LogEventLevel.Error);
        Assert.DoesNotContain(PrivateText, worker.Log.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LogFailure_AfterStart_SaysTheWorkerFailedAfterStart()
    {
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();

        logger.LogFailure(new IOException(PrivateText), started: true);

        var entry = Assert.Single(sink.Events);
        Assert.Equal("Worker failed after start: IOException", entry.RenderMessage());
        Assert.DoesNotContain(PrivateText, sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LogFailure_DuringStartup_SaysStartupFailedWithTheType()
    {
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();

        logger.LogFailure(new IOException(PrivateText), started: false);

        var entry = Assert.Single(sink.Events);
        Assert.Equal("Worker startup failed: IOException", entry.RenderMessage());
        Assert.DoesNotContain(PrivateText, sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LogFailure_InvalidOptions_ListsTheFailures()
    {
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        var exception = new OptionsValidationException("name", typeof(object), [SettingFailure]);

        logger.LogFailure(exception, started: false);

        var entry = Assert.Single(sink.Events);
        Assert.Equal($"Worker startup failed: OptionsValidationException {SettingFailure}", entry.RenderMessage());
    }

    private sealed class UncreatableJob : IJob
    {
        public UncreatableJob() =>
            throw new InvalidOperationException(PrivateText);

        public ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }
}
