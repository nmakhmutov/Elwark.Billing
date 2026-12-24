using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Health;

public sealed class CachedHealthCheck(
    IHealthCheck inner,
    string cacheKey,
    HybridCache cache,
    TimeProvider clock,
    IOptions<HealthOptions> options
) : IHealthCheck
{
    public const string TimeoutKey = "timeout";

    private readonly HybridCacheEntryOptions _entryOptions = new()
    {
        Expiration = options.Value.CacheDuration,
        LocalCacheExpiration = options.Value.CacheDuration,
        Flags = HybridCacheEntryFlags.DisableDistributedCache
    };

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        var result = await cache.GetOrCreateAsync(
                cacheKey,
                (check: this, context),
                static (state, _) => state.check.ProbeAsync(state.context),
                _entryOptions
            )
            .AsTask()
            .WaitAsync(cancellationToken);

        if (result.Healthy)
            return HealthCheckResult.Healthy();

        return result.TimedOut
            ? HealthCheckResult.Unhealthy(data: new Dictionary<string, object> { [TimeoutKey] = true })
            : HealthCheckResult.Unhealthy();
    }

    private async ValueTask<HealthProbeResult> ProbeAsync(HealthCheckContext context)
    {
        using var timeout = new CancellationTokenSource(options.Value.Timeout, clock);
        try
        {
            var result = await inner.CheckHealthAsync(context, timeout.Token).WaitAsync(timeout.Token);

            return new HealthProbeResult(result.Status == HealthStatus.Healthy, false);
        }
        catch (Exception)
        {
            return new HealthProbeResult(false, timeout.IsCancellationRequested);
        }
    }
}
