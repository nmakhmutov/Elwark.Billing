using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Caching;

public static class HybridCacheRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBillingHybridCache()
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddHybridCache(options =>
                options.DefaultEntryOptions = new HybridCacheEntryOptions
                {
                    Flags = HybridCacheEntryFlags.DisableDistributedCache
                });
            services.AddOptions<MemoryCacheOptions>().Configure<TimeProvider>((options, clock) =>
                options.Clock = new TimeProviderSystemClock(clock));

            return services;
        }
    }
}
