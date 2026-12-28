using Billing.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Health;

public static class HealthRegistration
{
    public const string HealthDataSourceKey = "health";
    public const string DatabaseCheckName = "database";
    public const string ReadyTag = "ready";

    private const string DatabaseCacheKey = "health:database";

    extension(IServiceCollection services)
    {
        internal void AddBillingHealthChecks()
        {
            services.AddOptionsWithValidateOnStart<HealthOptions, HealthOptions.Validator>()
                .BindConfiguration(HealthOptions.SectionPath);
            services.AddKeyedSingleton(
                HealthDataSourceKey,
                (provider, _) => provider.GetRequiredService<PostgresConnectionSettings>().CreateDataSource(
                    connection =>
                    {
                        connection.Pooling = false;
                        connection.Timeout = 2;
                        connection.CommandTimeout = 2;
                    }
                )
            );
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
