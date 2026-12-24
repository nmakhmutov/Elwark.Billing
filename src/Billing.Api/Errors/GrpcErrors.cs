using System.Globalization;
using Billing.Application;
using Elwark.Contracts.Common.V1;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.AspNetCore.Http.Features;

namespace Billing.Api.Errors;

internal static class GrpcErrors
{
    private const int MaximumViolations = 16;

    extension(FailureKind kind)
    {
        internal StatusCode ToGrpcStatus() =>
            kind switch
            {
                FailureKind.Invalid => StatusCode.InvalidArgument,
                FailureKind.Conflicting => StatusCode.Aborted,
                FailureKind.Precondition => StatusCode.FailedPrecondition,
                FailureKind.Duplicate => StatusCode.AlreadyExists,
                FailureKind.Missing => StatusCode.NotFound,
                FailureKind.Forbidden => StatusCode.PermissionDenied,
                FailureKind.Unavailable => StatusCode.Unavailable
            };
    }

    extension(Failure failure)
    {
        internal RpcException ToRpcException(ServerCallContext context)
        {
            var violations = failure is Failure.Validation validation
                ? validation.Errors
                    .Take(MaximumViolations)
                    .Select(ValidationViolation.From)
                    .Select(violation => new FieldViolation { Field = violation.Field, Rule = violation.Rule })
                : null;

            return failure.Kind
                .ToGrpcStatus()
                .ToRpcException(context, code: failure.Code, violations: violations);
        }
    }

    extension<T>(Result<T> result)
    {
        internal T ValueOrThrow(ServerCallContext context) =>
            result.Match(value => value, failure => throw failure.ToRpcException(context));
    }

    extension(int statusCode)
    {
        internal StatusCode ToGrpc() => statusCode switch
        {
            StatusCodes.Status400BadRequest => StatusCode.InvalidArgument,
            StatusCodes.Status401Unauthorized => StatusCode.Unauthenticated,
            StatusCodes.Status403Forbidden => StatusCode.PermissionDenied,
            StatusCodes.Status404NotFound => StatusCode.NotFound,
            StatusCodes.Status408RequestTimeout => StatusCode.DeadlineExceeded,
            StatusCodes.Status409Conflict => StatusCode.AlreadyExists,
            StatusCodes.Status413RequestEntityTooLarge or StatusCodes.Status429TooManyRequests =>
                StatusCode.ResourceExhausted,
            StatusCodes.Status503ServiceUnavailable => StatusCode.Unavailable,
            _ => StatusCode.Internal
        };
    }

    extension(StatusCode status)
    {
        internal RpcException ToRpcException(
            ServerCallContext context,
            string? message = null,
            string? code = null,
            IEnumerable<FieldViolation>? violations = null
        ) => ErrorDetail.From(status, context.GetHttpContext().TraceIdentifier, code, violations)
            .ToRpcException(new Status(status, message ?? status.SafeMessage));

        private string SafeMessage =>
            status switch
            {
                StatusCode.InvalidArgument => "The request is invalid.",
                StatusCode.Unauthenticated => "Valid authentication is required.",
                StatusCode.PermissionDenied => "The operation is not permitted.",
                StatusCode.NotFound => "The resource was not found.",
                StatusCode.AlreadyExists => "The resource already exists.",
                StatusCode.Aborted => "The resource was changed by another operation.",
                StatusCode.FailedPrecondition => "The operation is not allowed in the current state.",
                StatusCode.ResourceExhausted => "The request limit was exceeded.",
                StatusCode.Unavailable => "The service is unavailable.",
                StatusCode.Cancelled => "The call was cancelled.",
                StatusCode.DeadlineExceeded => "The call deadline was exceeded.",
                _ => "The call failed."
            };
    }

    extension(HttpContext context)
    {
        internal void CompleteGrpcSizeFailure()
        {
            var response = context.Response;
            var trailers = context.Features.Get<IHttpResponseTrailersFeature>()?.Trailers;
            var metadata = response.HasStarted ? trailers : response.Headers;
            if (metadata is null
                || metadata["grpc-status"] != ((int)StatusCode.ResourceExhausted).ToString(CultureInfo.InvariantCulture)
                || metadata.ContainsKey(ErrorDetail.TrailerName))
                return;

            var detail = ErrorDetail.From(StatusCode.ResourceExhausted, context.TraceIdentifier);
            metadata[ErrorDetail.TrailerName] = Convert.ToBase64String(detail.ToByteArray()).TrimEnd('=');
        }

        internal Task WriteGrpcFailure(StatusCode status, TimeSpan? retryAfter = null)
        {
            var detail = ErrorDetail.From(status, context.TraceIdentifier);
            if (retryAfter is { } delay)
                detail.RetryAfterMs = (long)Math.Ceiling(delay.TotalMilliseconds);

            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "application/grpc";
            context.Response.Headers["grpc-status"] = ((int)status).ToString();
            context.Response.Headers["grpc-message"] = Uri.EscapeDataString(status.SafeMessage);
            context.Response.Headers[ErrorDetail.TrailerName] = Convert.ToBase64String(detail.ToByteArray())
                .TrimEnd('=');

            return Task.CompletedTask;
        }
    }
}
