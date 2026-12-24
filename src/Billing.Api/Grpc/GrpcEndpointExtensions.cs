using Grpc.AspNetCore.Server;

namespace Billing.Api.Grpc;

internal static class GrpcEndpointExtensions
{
    extension(HttpContext context)
    {
        public bool IsGrpcEndpoint =>
            context.GetEndpoint()?.Metadata.GetMetadata<GrpcMethodMetadata>() is not null;
    }
}
