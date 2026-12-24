using System.Threading.RateLimiting;
using Billing.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal sealed class ProbeLimiter(IOptions<RateLimitOptions> options) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(probe =>
        RateLimitPartition.GetConcurrencyLimiter(probe, _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = options.Value.ProbeConcurrency,
            QueueLimit = 0
        })
    );

    public RateLimitLease AttemptAcquire(string probe) =>
        _limiter.AttemptAcquire(probe);

    public void Dispose() =>
        _limiter.Dispose();
}
