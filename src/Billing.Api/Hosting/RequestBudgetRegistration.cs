using Billing.Api.Configuration;
using Grpc.AspNetCore.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal static class RequestBudgetRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddRequestBudgets()
        {
            services.AddSingleton<IValidateOptions<TimeoutOptions>, TimeoutOptions.Validator>();
            services.AddOptions<TimeoutOptions>().BindConfiguration(TimeoutOptions.SectionPath).ValidateOnStart();
            services.AddRequestTimeouts();
            services.AddOptions<RequestTimeoutOptions>().Configure<IOptions<TimeoutOptions>>((options, timeouts) =>
            {
                options.DefaultPolicy = new RequestTimeoutPolicy
                {
                    Timeout = TimeSpan.FromSeconds(timeouts.Value.HttpSeconds),
                    TimeoutStatusCode = StatusCodes.Status408RequestTimeout
                };
                options.AddPolicy(RequestTimeoutPolicies.Webhook, new RequestTimeoutPolicy
                {
                    Timeout = TimeSpan.FromSeconds(timeouts.Value.WebhookSeconds),
                    TimeoutStatusCode = StatusCodes.Status503ServiceUnavailable
                });
                options.AddPolicy(
                    RequestTimeoutPolicies.Checkout,
                    TimeSpan.FromSeconds(timeouts.Value.GrpcCheckoutSeconds)
                );
                options.AddPolicy(
                    RequestTimeoutPolicies.Maintenance,
                    TimeSpan.FromSeconds(timeouts.Value.GrpcMaintenanceSeconds)
                );
            });
        }

        internal void AddRequestLimits()
        {
            services.AddSingleton<IValidateOptions<RequestLimitOptions>, RequestLimitOptions.Validator>();
            services.AddOptions<RequestLimitOptions>()
                .BindConfiguration(RequestLimitOptions.SectionPath)
                .ValidateOnStart();
            services.AddOptions<KestrelServerOptions>().Configure<IOptions<RequestLimitOptions>>((options, limits) =>
                options.Limits.MaxRequestBodySize = limits.Value.HttpBodyBytes
            );
            services.AddOptions<FormOptions>().Configure<IOptions<RequestLimitOptions>>((options, limits) =>
            {
                options.BufferBodyLengthLimit = limits.Value.HttpBodyBytes;
                options.MultipartBodyLengthLimit = limits.Value.HttpBodyBytes;
            });
            services.AddOptions<GrpcServiceOptions>().Configure<IOptions<RequestLimitOptions>>((options, limits) =>
                options.MaxReceiveMessageSize = limits.Value.GrpcReceiveBytes
            );
        }
    }
}
