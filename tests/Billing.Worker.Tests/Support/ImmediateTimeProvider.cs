using System.Collections.Concurrent;

namespace Billing.Worker.Tests.Support;

internal sealed class ImmediateTimeProvider : TimeProvider
{
    public ConcurrentQueue<TimeSpan> Delays { get; } = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Delays.Enqueue(dueTime);

        return base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
