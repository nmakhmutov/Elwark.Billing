using Billing.Domain.Extensions;
using Microsoft.Extensions.Internal;

namespace Billing.Infrastructure.Caching;

internal sealed class TimeProviderSystemClock(TimeProvider clock) : ISystemClock
{
    public DateTimeOffset UtcNow => clock.UtcNow;
}
