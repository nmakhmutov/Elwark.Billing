using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Health;

public static class HealthRegistration
{
    public const string DatabaseCheckName = "database";
    public const string ReadyTag = "ready";

    private const string DatabaseCacheKey = "health:database";

    extension(IServiceCollection services)
    {
        internal void AddBillingHealthChecks()
        {
            services.AddSingleton<IValidateOptions<HealthOptions>, HealthOptions.Validator>();
            services.AddOptions<HealthOptions>()
                .BindConfiguration(HealthOptions.SectionPath)
                .ValidateOnStart();
            services.AddSingleton<DatabaseHealthCheck>();
            services.AddKeyedSingleton(
                DatabaseCheckName,
                (provider, _) => new CachedHealthCheck(
                    provider.GetRequiredService<DatabaseHealthCheck>(),
                    DatabaseCacheKey,
                    provider.GetRequiredService<HybridCache>(),
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<IOptions<HealthOptions>>()
                )
            );
            services.AddHealthChecks().Add(new HealthCheckRegistration(
                DatabaseCheckName,
                provider => provider.GetRequiredKeyedService<CachedHealthCheck>(DatabaseCheckName),
                HealthStatus.Unhealthy,
                [ReadyTag]
            ));
        }
    }
}
