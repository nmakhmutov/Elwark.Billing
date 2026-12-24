using Billing.Domain.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Domain.Tests.Extensions;

public sealed class TimeProviderExtensionsTests
{
    private const int GuidLength = 16;
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 30, 0, TimeSpan.FromHours(3));

    [Fact]
    public void NewGuid_FakeClock_ReturnsVersion7FromClock()
    {
        var clock = new FakeTimeProvider(Now);

        var guid = clock.NewGuid();

        Assert.Equal(7, guid.Version);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), ReadTimestampMilliseconds(guid));
    }

    [Fact]
    public void UtcNow_OffsetClock_ReturnsUtcOffset()
    {
        var clock = new FakeTimeProvider(Now);

        var utcNow = clock.UtcNow;

        Assert.Equal(TimeSpan.Zero, utcNow.Offset);
        Assert.Equal(Now, utcNow);
    }

    private static long ReadTimestampMilliseconds(Guid guid)
    {
        Span<byte> bytes = stackalloc byte[GuidLength];
        guid.TryWriteBytes(bytes, bigEndian: true, out _);

        return (long)System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(bytes) >> 16;
    }
}
