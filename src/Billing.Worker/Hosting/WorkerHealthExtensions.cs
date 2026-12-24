using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Billing.Worker.Hosting;

internal static class WorkerHealthExtensions
{
    public const string HealthPath = "/healthz";
    public const string ReadyPath = "/readyz";
    public const string ReadyTag = "ready";

    extension(WebApplication app)
    {
        internal void MapBillingWorkerHealth()
        {
            app.MapHealthChecks(HealthPath, new HealthCheckOptions { Predicate = static _ => false })
                .ShortCircuit();
            app.MapHealthChecks(
                    ReadyPath,
                    new HealthCheckOptions { Predicate = static check => check.Tags.Contains(ReadyTag) }
                )
                .ShortCircuit();
        }
    }
}
