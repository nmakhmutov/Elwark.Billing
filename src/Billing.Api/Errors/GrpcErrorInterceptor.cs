using Billing.Domain;
using Elwark.Contracts;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.EntityFrameworkCore;

namespace Billing.Api.Errors;

internal sealed partial class GrpcErrorInterceptor(ILogger<GrpcErrorInterceptor> logger) : Interceptor
{
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation
    ) => InvokeAsync(context, () => continuation(request, context));

    public override Task ServerStreamingServerHandler<TRequest, TResponse>(
        TRequest request,
        IServerStreamWriter<TResponse> responseStream,
        ServerCallContext context,
        ServerStreamingServerMethod<TRequest, TResponse> continuation
    ) => InvokeAsync(context, async () =>
    {
        await continuation(request, responseStream, context);

        return true;
    });

    public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream,
        ServerCallContext context,
        ClientStreamingServerMethod<TRequest, TResponse> continuation
    ) => InvokeAsync(context, () => continuation(requestStream, context));

    public override Task DuplexStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream,
        IServerStreamWriter<TResponse> responseStream,
        ServerCallContext context,
        DuplexStreamingServerMethod<TRequest, TResponse> continuation
    ) => InvokeAsync(context, async () =>
    {
        await continuation(requestStream, responseStream, context);

        return true;
    });

    private async Task<T> InvokeAsync<T>(ServerCallContext context, Func<Task<T>> continuation)
    {
        try
        {
            var response = await continuation();
            context.CancellationToken.ThrowIfCancellationRequested();

            return response;
        }
        catch (Exception exception) when (exception is not ErrorDetail.GrpcProtocolException)
        {
            var error = Translate(context, exception);
            if (error.StatusCode is StatusCode.Internal or StatusCode.Unavailable)
                LogUnexpectedFailure(exception.GetType().Name, context.GetHttpContext().TraceIdentifier);

            throw error;
        }
    }

    private static RpcException Translate(ServerCallContext context, Exception exception) =>
        exception switch
        {
            OperationCanceledException when IsTimedOut(context) =>
                StatusCode.DeadlineExceeded.ToRpcException(context),
            OperationCanceledException when context.CancellationToken.IsCancellationRequested =>
                StatusCode.Cancelled.ToRpcException(context),
            InvalidWireValueException wire => StatusCode.InvalidArgument.ToRpcException(
                context,
                violations: [new FieldViolation { Field = wire.Field, Rule = wire.Rule }]
            ),
            RpcException rpc => rpc.StatusCode.ToRpcException(context),
            BadHttpRequestException badRequest => badRequest.StatusCode.ToGrpc().ToRpcException(context),
            DbUpdateConcurrencyException => StatusCode.Aborted.ToRpcException(context),
            DomainException domain => StatusCode.FailedPrecondition.ToRpcException(context, code: domain.Code),
            _ when exception.IsTransientStorageFailure =>
                StatusCode.Unavailable.ToRpcException(context, "Storage is unavailable."),
            _ => StatusCode.Internal.ToRpcException(context)
        };

    private static bool IsTimedOut(ServerCallContext context) =>
        context.GetHttpContext().Features.Get<IHttpRequestTimeoutFeature>() is
        {
            RequestTimeoutToken.IsCancellationRequested: true
        };

    [LoggerMessage(LogLevel.Error, "Call failed with {ExceptionType} (trace {TraceId})")]
    private partial void LogUnexpectedFailure(string exceptionType, string traceId);
}
