using Billing.Api.Errors;

namespace Billing.Api.Grpc;

internal static class GrpcRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddGrpcHosting()
        {
            services.AddGrpc(options =>
            {
                options.IgnoreUnknownServices = true;
                options.Interceptors.Add<GrpcErrorInterceptor>();
            });
        }
    }
}
