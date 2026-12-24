using Billing.Api.Configuration;
using Billing.Api.Errors;
using Grpc.AspNetCore.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal sealed class RequestLimitMiddleware(RequestDelegate next, IOptions<RequestLimitOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<GrpcMethodMetadata>() is not null)
        {
            if (feature is { IsReadOnly: false })
                feature.MaxRequestBodySize = null;

            await next(context);
            context.CompleteGrpcSizeFailure();

            return;
        }

        var globalLimit = options.Value.HttpBodyBytes;
        var endpointLimit = endpoint?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
        var limit = Math.Min(endpointLimit ?? globalLimit, globalLimit);
        if (context.Request.ContentLength > limit)
        {
            await StatusCodes.Status413RequestEntityTooLarge.ToProblem().ExecuteAsync(context);

            return;
        }

        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = limit;

        await next(context);
    }
}
