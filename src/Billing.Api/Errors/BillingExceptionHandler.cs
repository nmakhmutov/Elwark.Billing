using System.Text.Json;
using Billing.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Billing.Api.Errors;

internal sealed partial class BillingExceptionHandler(
    IProblemDetailsService problems,
    ILogger<BillingExceptionHandler> logger
) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        if (context.RequestAborted.IsCancellationRequested)
        {
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

            return true;
        }

        var problem = ToProblem(exception);
        context.Response.StatusCode = problem.Status!.Value;
        if (problem.Status >= StatusCodes.Status500InternalServerError)
            LogUnexpectedFailure(exception.GetType().Name, context.TraceIdentifier);

        await problems.WriteAsync(
            new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem, Exception = exception }
        );

        return true;
    }

    private static ProblemDetails ToProblem(Exception exception) =>
        exception switch
        {
            DomainException domain => StatusCodes.Status409Conflict.ToProblemDetails(
                JsonNamingPolicy.KebabCaseLower.ConvertName(domain.Code)
            ),
            DbUpdateConcurrencyException => StatusCodes.Status409Conflict.ToProblemDetails("concurrent-update"),
            BadHttpRequestException badRequest => badRequest.StatusCode.ToProblemDetails(),
            _ when exception.IsTransientStorageFailure =>
                StatusCodes.Status503ServiceUnavailable.ToProblemDetails(),
            _ => StatusCodes.Status500InternalServerError.ToProblemDetails()
        };

    [LoggerMessage(LogLevel.Error, "Request failed with {ExceptionType} (trace {TraceId})")]
    private partial void LogUnexpectedFailure(string exceptionType, string traceId);
}
