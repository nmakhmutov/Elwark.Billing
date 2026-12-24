using Billing.Worker.Time;
using Grpc.Core;
using Quartz;

namespace Billing.Worker.Jobs;

[DisallowConcurrentExecution]
internal abstract partial class MaintenanceJob(TimeProvider clock, IHostApplicationLifetime lifetime, ILogger logger)
    : IJob
{
    public static readonly TimeSpan CallDeadline = TimeSpan.FromMinutes(2);

    public static readonly IReadOnlyList<TimeSpan> RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            lifetime.ApplicationStopping
        );
        try
        {
            var options = new CallOptions(
                deadline: clock.UtcNow.UtcDateTime.Add(CallDeadline),
                cancellationToken: linked.Token
            );
            await CallWithRetryAsync(options);
        }
        catch (Exception exception) when (linked.IsCancellationRequested
            && exception is OperationCanceledException or RpcException { StatusCode: StatusCode.Cancelled })
        {
        }
        catch (RpcException exception)
        {
            var cause = exception.Status.DebugException ?? exception;
            LogRpcFailed(GetType().Name, exception.StatusCode, cause.GetType().Name);

            throw new JobExecutionException("The maintenance RPC failed.");
        }
        catch (OperationCanceledException exception)
        {
            LogTimedOut(GetType().Name, exception.GetType().Name);

            throw new JobExecutionException("The maintenance call timed out.");
        }
        catch (Exception exception)
        {
            LogFailed(GetType().Name, exception.GetType().Name);

            throw new JobExecutionException("The maintenance job failed.");
        }
    }

    protected abstract Task CallAsync(CallOptions options);

    private async Task CallWithRetryAsync(CallOptions options)
    {
        foreach (var delay in RetryDelays)
        {
            try
            {
                await CallAsync(options);

                return;
            }
            catch (RpcException exception) when (exception.StatusCode == StatusCode.Unavailable
                && clock.UtcNow.UtcDateTime + delay < options.Deadline)
            {
                await Task.Delay(delay, clock, options.CancellationToken);
            }
        }

        await CallAsync(options);
    }

    [LoggerMessage(LogLevel.Warning, "{Job} failed with status {Status} caused by {Cause}.")]
    private partial void LogRpcFailed(string job, StatusCode status, string cause);

    [LoggerMessage(LogLevel.Warning, "{Job} failed with a timeout caused by {Cause}.")]
    private partial void LogTimedOut(string job, string cause);

    [LoggerMessage(LogLevel.Warning, "{Job} failed with {Cause}.")]
    private partial void LogFailed(string job, string cause);
}
