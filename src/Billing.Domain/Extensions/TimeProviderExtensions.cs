namespace Billing.Domain.Extensions;

public static class TimeProviderExtensions
{
    extension(TimeProvider clock)
    {
        public DateTimeOffset UtcNow =>
            clock.GetUtcNow().ToUniversalTime();

        public Guid NewGuid() =>
            Guid.CreateVersion7(clock.UtcNow);
    }
}
