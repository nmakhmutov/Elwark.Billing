using Billing.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Billing.Api.Grpc;

internal sealed class GrpcPortMiddleware(RequestDelegate next, IOptions<NetworkOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.IsGrpcEndpoint != (context.Connection.LocalPort == options.Value.GrpcPort))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;

            return;
        }

        await next(context);
    }
}
