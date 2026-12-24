using Billing.Infrastructure.Health;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Billing.Api.Hosting;

internal static class HealthEndpoints
{
    public const string LivenessPath = "/healthz";
    public const string ReadinessPath = "/readyz";

    extension(IEndpointRouteBuilder endpoints)
    {
        internal void MapHealth()
        {
            endpoints.MapHealthChecks(LivenessPath, new HealthCheckOptions { Predicate = static _ => false })
                .AllowAnonymous()
                .ShortCircuit();
            endpoints.MapHealthChecks(
                    ReadinessPath,
                    new HealthCheckOptions
                    {
                        Predicate = static check => check.Tags.Contains(HealthRegistration.ReadyTag),
                        ResultStatusCodes =
                        {
                            [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable
                        },
                        ResponseWriter = static (context, report) =>
                        {
                            if (report.Entries.Values.Any(
                                entry => entry.Data.ContainsKey(CachedHealthCheck.TimeoutKey)
                            ))
                                context.Features.Set(new ProbeBudgetExhausted());

                            context.Response.ContentType = "text/plain";

                            return context.Response.WriteAsync(
                                report.Status == HealthStatus.Healthy ? "Healthy" : "Unhealthy",
                                context.RequestAborted
                            );
                        }
                    }
                )
                .AllowAnonymous()
                .ShortCircuit();
        }
    }

    extension(PathString path)
    {
        internal string? ProbeRoute
        {
            get
            {
                var value = path.Value?.TrimEnd('/');

                return string.Equals(value, LivenessPath, StringComparison.OrdinalIgnoreCase)
                    ? LivenessPath
                    : string.Equals(value, ReadinessPath, StringComparison.OrdinalIgnoreCase)
                        ? ReadinessPath
                        : null;
            }
        }
    }
}
