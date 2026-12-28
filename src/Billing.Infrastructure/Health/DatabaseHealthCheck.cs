using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Billing.Infrastructure.Health;

internal sealed class DatabaseHealthCheck(
    [FromKeyedServices(HealthRegistration.HealthDataSourceKey)] NpgsqlDataSource dataSource
) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }
}
