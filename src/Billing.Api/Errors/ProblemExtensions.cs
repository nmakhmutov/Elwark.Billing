using System.Text.Json;
using Billing.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Billing.Api.Errors;

internal static class ProblemExtensions
{
    private const int MaximumViolations = 16;

    extension(FailureKind kind)
    {
        internal int ToHttpStatus() =>
            kind switch
            {
                FailureKind.Invalid => StatusCodes.Status400BadRequest,
                FailureKind.Conflicting or FailureKind.Precondition or FailureKind.Duplicate =>
                    StatusCodes.Status409Conflict,
                FailureKind.Missing => StatusCodes.Status404NotFound,
                FailureKind.Forbidden => StatusCodes.Status403Forbidden,
                FailureKind.Unavailable => StatusCodes.Status503ServiceUnavailable
            };
    }

    extension(Failure failure)
    {
        internal IResult ToProblem() =>
            new ProblemResult(failure.ToProblemDetails());

        internal ProblemDetails ToProblemDetails()
        {
            var problem = failure.Kind
                .ToHttpStatus()
                .ToProblemDetails(JsonNamingPolicy.KebabCaseLower.ConvertName(failure.Code));
            if (failure is Failure.Validation validation)
            {
                problem.Extensions["violations"] = validation.Errors
                    .Take(MaximumViolations)
                    .Select(ValidationViolation.From)
                    .ToArray();
            }

            return problem;
        }
    }

    extension(int statusCode)
    {
        internal IResult ToProblem(string? code = null) =>
            new ProblemResult(statusCode.ToProblemDetails(code));

        internal ProblemDetails ToProblemDetails(string? code = null)
        {
            var problem = new ProblemDetails { Status = statusCode, Title = statusCode.ProblemTitle };
            if (code is not null)
                problem.Extensions["code"] = code;

            return problem;
        }

        private string ProblemTitle =>
            ReasonPhrases.GetReasonPhrase(statusCode) is { Length: > 0 } title ? title : "HTTP error";

        private string ProblemCode =>
            statusCode switch
            {
                StatusCodes.Status400BadRequest => "invalid-request",
                StatusCodes.Status401Unauthorized => "unauthorized",
                StatusCodes.Status403Forbidden => "forbidden",
                StatusCodes.Status404NotFound => "not-found",
                StatusCodes.Status405MethodNotAllowed => "method-not-allowed",
                StatusCodes.Status408RequestTimeout => "request-timeout",
                StatusCodes.Status409Conflict => "conflict",
                StatusCodes.Status413RequestEntityTooLarge => "payload-too-large",
                StatusCodes.Status415UnsupportedMediaType => "unsupported-media-type",
                StatusCodes.Status429TooManyRequests => "too-many-requests",
                StatusCodes.Status500InternalServerError => "internal",
                StatusCodes.Status503ServiceUnavailable => "service-unavailable",
                _ => "http-error"
            };
    }

    extension(ProblemDetails problem)
    {
        internal void Complete(HttpContext context)
        {
            context.Response.Headers.CacheControl = "no-store";
            var status = problem.Status ?? context.Response.StatusCode;
            problem.Status = status;
            problem.Title ??= status.ProblemTitle;
            problem.Extensions.TryAdd("code", status.ProblemCode);
            problem.Extensions.TryAdd("traceId", context.TraceIdentifier);
        }
    }
}
