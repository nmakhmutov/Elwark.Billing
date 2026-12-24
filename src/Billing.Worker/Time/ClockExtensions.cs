namespace Billing.Worker.Time;

internal static class ClockExtensions
{
    extension(TimeProvider clock)
    {
        internal DateTimeOffset UtcNow =>
            clock.GetUtcNow();
    }
}
