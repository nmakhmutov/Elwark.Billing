namespace Billing.Infrastructure.Persistence;

internal static class ReadableTimestamps
{
    public static readonly DateTimeOffset Earliest = DateTimeOffset.MinValue.AddMicroseconds(1);
    public static readonly DateTimeOffset Latest = DateTimeOffset.MaxValue.AddMicroseconds(-1);
}
