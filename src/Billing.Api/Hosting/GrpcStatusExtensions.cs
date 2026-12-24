using System.Globalization;
using Billing.Domain.Extensions;
using Grpc.Core;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Primitives;

namespace Billing.Api.Hosting;

internal static class GrpcStatusExtensions
{
    private const string GrpcStatus = "grpc-status";

    extension(HttpContext context)
    {
        internal StatusCode? ReadGrpcStatus(bool canceled, bool failed)
        {
            var trailers = context.Features.Get<IHttpResponseTrailersFeature>()?.Trailers;
            var value = trailers?[GrpcStatus] ?? StringValues.Empty;
            if (value.IsEmpty)
                value = context.Response.Headers[GrpcStatus];

            if (int.TryParse(value, CultureInfo.InvariantCulture, out var code) && Enum.IsDefined((StatusCode)code))
                return (StatusCode)code;

            return context.Response.StatusCode switch
            {
                _ when canceled => StatusCode.Cancelled,
                _ when failed => StatusCode.Internal,
                StatusCodes.Status401Unauthorized => StatusCode.Unauthenticated,
                StatusCodes.Status403Forbidden => StatusCode.PermissionDenied,
                StatusCodes.Status404NotFound => StatusCode.Unimplemented,
                StatusCodes.Status429TooManyRequests or StatusCodes.Status502BadGateway
                    or StatusCodes.Status503ServiceUnavailable or StatusCodes.Status504GatewayTimeout =>
                        StatusCode.Unavailable,
                _ => null
            };
        }
    }
}
