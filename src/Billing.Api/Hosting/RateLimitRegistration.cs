using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Billing.Api.Configuration;
using Billing.Api.Errors;
using Billing.Api.Grpc;
using Grpc.Core;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal static class RateLimitRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddRequestRateLimits()
        {
            services.AddSingleton<IValidateOptions<RateLimitOptions>, RateLimitOptions.Validator>();
            services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.SectionPath).ValidateOnStart();
            services.AddSingleton<ProbeLimiter>();
            services.AddRateLimiter();
            (string Name, Func<RateLimitOptions, RateLimitOptions.Bucket> GetBucket)[] policies =
            [
                (RateLimitPolicies.Checkout, limits => limits.Checkout),
                (RateLimitPolicies.Grpc, limits => limits.Grpc),
                (RateLimitPolicies.Receipts, limits => limits.Receipts),
                (RateLimitPolicies.Webhook, limits => limits.Webhook)
            ];
            foreach (var (name, getBucket) in policies)
            {
                services.AddOptions<TokenBucketRateLimiterOptions>(name)
                    .Configure<IOptions<RateLimitOptions>>((options, limits) =>
                        getBucket(limits.Value).Configure(options)
                    );
            }

            services.AddOptions<RateLimiterOptions>()
                .Configure<IOptionsMonitor<TokenBucketRateLimiterOptions>>((options, buckets) =>
                {
                    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                    options.OnRejected = (rejected, _) => new ValueTask(
                        rejected.HttpContext.RateLimitRejected(rejected.Lease)
                    );
                    foreach (var (name, _) in policies)
                    {
                        options.AddPolicy(name, context => RateLimitPartition.GetTokenBucketLimiter(
                            context.RateLimitKey, _ => buckets.Get(name)
                        ));
                    }
                });
        }
    }

    extension(HttpContext context)
    {
        internal string RateLimitKey
        {
            get
            {
                if (context.User.Identity?.IsAuthenticated != true
                    || context.User.FindFirstValue("client_id") is not { Length: > 0 } caller)
                    return $"network:{context.GetClientNetwork()}";

                var subject = context.User.FindFirstValue("sub");

                return subject is null || subject == caller
                    ? $"caller:{caller}"
                    : $"caller:{caller}:{subject}";
            }
        }

        private Task RateLimitRejected(RateLimitLease lease)
        {
            var delay = lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) && retry > TimeSpan.Zero
                ? retry
                : TimeSpan.FromSeconds(1);
            if (context.IsGrpcEndpoint)
                return context.WriteGrpcFailure(StatusCode.ResourceExhausted, retryAfter: delay);

            context.Response.Headers.RetryAfter = Math.Ceiling(delay.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);

            return StatusCodes.Status429TooManyRequests.ToProblem().ExecuteAsync(context);
        }
    }
}
