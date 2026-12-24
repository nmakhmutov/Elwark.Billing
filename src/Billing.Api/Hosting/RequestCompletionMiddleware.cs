using System.Diagnostics;
using Grpc.AspNetCore.Server;
using Grpc.Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace Billing.Api.Hosting;

internal sealed partial class RequestCompletionMiddleware(
    RequestDelegate next,
    ILogger<RequestCompletionMiddleware> logger
)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();
        var failed = false;
        try
        {
            await next(context);
        }
        catch
        {
            failed = true;

            throw;
        }
        finally
        {
            var canceled = context.RequestAborted.IsCancellationRequested;
            var statusCode = context.Response.HasStarted || (!failed && !canceled)
                ? context.Response.StatusCode
                : canceled ? StatusCodes.Status499ClientClosedRequest : StatusCodes.Status500InternalServerError;
            var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
            var probe = context.Request.Path.ProbeRoute;
            var route = (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? probe;
            var grpcMethod = endpoint?.Metadata.GetMetadata<GrpcMethodMetadata>()?.Method.FullName;
            var grpcStatus = grpcMethod is null ? null : context.ReadGrpcStatus(canceled, failed);
            var probeBudgetExhausted = context.Features.Get<ProbeBudgetExhausted>() is not null;
            var level = (statusCode, grpcStatus) switch
            {
                _ when probeBudgetExhausted => LogLevel.Warning,
                (408 or 413 or 429 or 504, _) => LogLevel.Warning,
                (_, StatusCode.ResourceExhausted or StatusCode.DeadlineExceeded) => LogLevel.Warning,
                _ when canceled || grpcStatus == StatusCode.Cancelled => LogLevel.Information,
                _ when failed => LogLevel.Error,
                ( >= 500, _) or (_, StatusCode.Internal or StatusCode.Unknown
                    or StatusCode.DataLoss or StatusCode.Unavailable) => LogLevel.Error,
                (200, _) when probe is not null => LogLevel.Debug,
                _ => LogLevel.Information
            };
            var method = HttpMethods.GetCanonicalizedValue(context.Request.Method);
            LogCompletion(
                level,
                context.TraceIdentifier,
                method is "GET" or "HEAD" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS" or "CONNECT" or "TRACE"
                    ? method
                    : "OTHER",
                route,
                statusCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                grpcMethod,
                grpcStatus?.ToString()
            );
        }
    }

    [LoggerMessage(
        Message = "Request {RequestMethod} {RoutePattern} completed with {StatusCode} in {ElapsedMilliseconds:0.000} ms"
            + " (trace {TraceId}, gRPC {GrpcMethod} {GrpcStatus})"
    )]
    private partial void LogCompletion(
        LogLevel level,
        string traceId,
        string requestMethod,
        string? routePattern,
        int statusCode,
        double elapsedMilliseconds,
        string? grpcMethod,
        string? grpcStatus
    );
}
