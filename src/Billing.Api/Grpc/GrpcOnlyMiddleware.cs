using System.Collections.Frozen;
using Billing.Api.Configuration;
using Grpc.AspNetCore.Server;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Billing.Api.Grpc;

internal sealed class GrpcOnlyMiddleware(
    RequestDelegate next,
    IOptions<NetworkOptions> options,
    EndpointDataSource endpoints
)
{
    private const string GrpcContentType = "application/grpc";

    private readonly Lazy<FrozenSet<string>> _methods = new(() => endpoints.Endpoints
        .Select(endpoint => endpoint.Metadata.GetMetadata<GrpcMethodMetadata>())
        .OfType<GrpcMethodMetadata>()
        .Select(metadata => metadata.Method.FullName)
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase)
    );

    public async Task InvokeAsync(HttpContext context)
    {
        var port = context.Connection.LocalPort;
        var network = options.Value;
        if ((port == network.GrpcPort && !IsGrpcMethodCall(context.Request))
            || (network.PublicPort is > 0 && port != 0 && port != network.PublicPort && port != network.GrpcPort))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;

            return;
        }

        await next(context);
    }

    private bool IsGrpcMethodCall(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        && request.Path.Value is { } path
        && _methods.Value.Contains(path)
        && MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType)
        && (contentType.MediaType.Equals(GrpcContentType, StringComparison.OrdinalIgnoreCase)
            || contentType.MediaType.StartsWith(GrpcContentType + "+", StringComparison.OrdinalIgnoreCase));
}
