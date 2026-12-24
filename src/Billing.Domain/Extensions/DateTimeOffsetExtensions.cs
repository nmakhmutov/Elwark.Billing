namespace Billing.Domain.Extensions;

public static class DateTimeOffsetExtensions
{
    extension(DateTimeOffset value)
    {
        public DateTimeOffset ToStoredPrecision()
        {
            var utc = value.ToUniversalTime();

            return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
        }
    }
}
