using System.Diagnostics;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Billing.Application;

internal sealed partial class RequestLoggingBehavior<TRequest, TResponse>(
    ILogger<RequestLoggingBehavior<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse> where TRequest : IMessage
{
    public async ValueTask<TResponse> Handle(
        TRequest request,
        MessageHandlerDelegate<TRequest, TResponse> next,
        CancellationToken ct
    )
    {
        var start = Stopwatch.GetTimestamp();
        var completed = false;
        try
        {
            var response = await next(request, ct);
            completed = true;

            return response;
        }
        finally
        {
            RequestFinished(typeof(TRequest).Name, completed, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
    }

    [LoggerMessage(
        LogLevel.Information,
        "Billing {RequestType} finished in {ElapsedMilliseconds} ms. Completed {Completed}"
    )]
    private partial void RequestFinished(string requestType, bool completed, double elapsedMilliseconds);
}
