using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

internal sealed partial class RateLimitOptions
{
    public const string SectionPath = "RateLimit";

    [Range(1, 1_024)]
    public int ProbeConcurrency { get; init; } = 1;

    [Required, ValidateObjectMembers]
    public Bucket Checkout { get; init; } = new() { Burst = 20, RequestsPerMinute = 30 };

    [Required, ValidateObjectMembers]
    public Bucket Grpc { get; init; } = new() { Burst = 120, RequestsPerMinute = 600 };

    [Required, ValidateObjectMembers]
    public Bucket Receipts { get; init; } = new() { Burst = 600, RequestsPerMinute = 1_200 };

    [Required, ValidateObjectMembers]
    public Bucket Webhook { get; init; } = new() { Burst = 120, RequestsPerMinute = 600 };

    internal sealed class Bucket
    {
        [Range(1, 100_000)]
        public int Burst { get; init; }

        [Range(1, 60_000)]
        public int RequestsPerMinute { get; init; }

        public void Configure(TokenBucketRateLimiterOptions options)
        {
            options.TokenLimit = Burst;
            options.TokensPerPeriod = 1;
            options.ReplenishmentPeriod = TimeSpan.FromMinutes(1) / RequestsPerMinute;
            options.QueueLimit = 0;
        }
    }

    [OptionsValidator]
    internal sealed partial class Validator : IValidateOptions<RateLimitOptions>;
}
