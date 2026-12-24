using Billing.Worker.Time;
using Microsoft.Extensions.Internal;

namespace Billing.Worker.Caching;

internal sealed class TimeProviderSystemClock(TimeProvider clock) : ISystemClock
{
    public DateTimeOffset UtcNow =>
        clock.UtcNow;
}
