using System.Collections.Concurrent;
using Elwark.Contracts.Billing.Maintenance.V1;
using Grpc.Core;

namespace Billing.Worker.Tests.Support;

internal sealed class FakeMaintenanceService : CallInvoker
{
    private int _calls;

    public ConcurrentQueue<RecordedCall> Calls { get; } = new();

    public Queue<StatusCode> Failures { get; } = new();

    public long ClearedCount { get; init; }

    public long ProcessedCount { get; init; }

    public long RetryScheduledCount { get; init; }

    public long DeliveredCount { get; init; }

    public Action? Called { get; init; }

    public TaskCompletionSource SecondCall { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        Method<TRequest, TResponse> method,
        string? host,
        CallOptions options,
        TRequest request
    )
    {
        Calls.Enqueue(new RecordedCall(method.FullName, request, options));
        if (Interlocked.Increment(ref _calls) == 2)
            SecondCall.TrySetResult();

        Called?.Invoke();

        var task = Failures.TryDequeue(out var failure)
            ? Task.FromException<TResponse>(new RpcException(new Status(failure, "private-status-detail")))
            : Task.FromResult((TResponse)Respond(typeof(TResponse)));

        return new AsyncUnaryCall<TResponse>(
            task,
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { }
        );
    }

    private object Respond(Type response) =>
        response == typeof(ProcessProviderEventsResponse)
            ? new ProcessProviderEventsResponse
            {
                ProcessedCount = ProcessedCount,
                RetryScheduledCount = RetryScheduledCount
            }
            : response == typeof(DeliverBillingEventsResponse)
                ? new DeliverBillingEventsResponse
                {
                    DeliveredCount = DeliveredCount,
                    RetryScheduledCount = RetryScheduledCount
                }
                : new ClearExpiredCheckoutUrlsResponse { ClearedCount = ClearedCount };

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(
        Method<TRequest, TResponse> method,
        string? host,
        CallOptions options,
        TRequest request
    ) =>
        throw new InvalidOperationException("Synchronous RPCs are forbidden in Worker.");

    public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
        Method<TRequest, TResponse> method,
        string? host,
        CallOptions options,
        TRequest request
    ) =>
        throw new InvalidOperationException("Server streams are outside the maintenance contract.");

    public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
        Method<TRequest, TResponse> method,
        string? host,
        CallOptions options
    ) =>
        throw new InvalidOperationException("Client streams are outside the maintenance contract.");

    public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
        Method<TRequest, TResponse> method,
        string? host,
        CallOptions options
    ) =>
        throw new InvalidOperationException("Duplex streams are outside the maintenance contract.");

    public sealed record RecordedCall(string Method, object Request, CallOptions Options);
}
