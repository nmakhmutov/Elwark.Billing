using Billing.Domain;
using Xunit;

namespace Billing.Domain.Tests;

public sealed class EventIdTests
{
    [Fact]
    public void New_GeneratesUuidVersion7()
    {
        var id = EventId.New();

        Assert.Equal(7, id.Value.Version);
        Assert.False(id.IsEmpty);
    }

    [Fact]
    public void Create_EmptyGuid_Throws()
    {
        Assert.Throws<ArgumentException>(() => new EventId(Guid.Empty));
        Assert.True(default(EventId).IsEmpty);
    }
}
