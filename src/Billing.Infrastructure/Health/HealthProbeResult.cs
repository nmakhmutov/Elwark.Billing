using System.ComponentModel;

namespace Billing.Infrastructure.Health;

[ImmutableObject(true)]
internal sealed record HealthProbeResult(bool Healthy, bool TimedOut);
