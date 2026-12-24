using Mediator;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Behaviors;

public sealed class RequestLoggingBehavior<TRequest, TResponse>(
    MediatorDiagnostics diagnostics,
    ILogger<RequestLoggingBehavior<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IMessage
    where TResponse : IResult<TResponse>
{
    public async ValueTask<TResponse> Handle(
        TRequest request,
        MessageHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken
    )
    {
        using var observation = new RequestObservation(diagnostics, typeof(TRequest).Name, cancellationToken, logger);
        try
        {
            var response = await next(request, cancellationToken);
            observation.Complete(response.IsFailure);

            return response;
        }
        catch (Exception exception)
        {
            observation.Fail(exception);
            throw;
        }
    }
}
