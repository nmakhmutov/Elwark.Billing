using Billing.Infrastructure.Caching;
using Billing.Infrastructure.Health;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Infrastructure.Tests.Health;

public sealed class CachedHealthCheckTests
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(2);
    private readonly FakeTimeProvider _clock = new();
    private readonly QueuedCheck _inner = new(HealthCheckResult.Healthy(), HealthCheckResult.Unhealthy());

    [Fact]
    public async Task CheckHealth_WithinCacheDuration_ReturnsCachedResult()
    {
        await using var services = Services();
        var check = Check(services);
        await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealth_AfterCacheDuration_ProbesAgain()
    {
        await using var services = Services();
        var check = Check(services);
        await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
        _clock.Advance(CacheDuration * 2);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task CheckHealth_ProbeThrows_ReturnsUnhealthyWithoutDetails()
    {
        await using var services = Services();
        var check = Check(services, new QueuedCheck());

        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Null(result.Exception);
    }

    private ServiceProvider Services() =>
        new ServiceCollection()
            .AddSingleton<TimeProvider>(_clock)
            .AddBillingHybridCache()
            .BuildServiceProvider();

    private CachedHealthCheck Check(IServiceProvider services, IHealthCheck? inner = null) =>
        new(
            inner ?? _inner,
            "health:test",
            services.GetRequiredService<HybridCache>(),
            _clock,
            Options.Create(new HealthOptions { CacheDuration = CacheDuration })
        );

    private sealed class QueuedCheck(params HealthCheckResult[] results) : IHealthCheck
    {
        private readonly Queue<HealthCheckResult> _results = new(results);

        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(_results.Dequeue());
    }
}
