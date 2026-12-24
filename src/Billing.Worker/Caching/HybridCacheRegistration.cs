using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billing.Worker.Caching;

internal static class HybridCacheRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddBillingWorkerHybridCache()
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddHybridCache(options =>
                options.DefaultEntryOptions = new HybridCacheEntryOptions
                {
                    Flags = HybridCacheEntryFlags.DisableDistributedCache
                });
            services.AddOptions<MemoryCacheOptions>().Configure<TimeProvider>((options, clock) =>
                options.Clock = new TimeProviderSystemClock(clock));
        }
    }
}
