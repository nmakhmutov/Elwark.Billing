using System.Text.Json;

namespace Billing.Domain.Tests;

public sealed class IdentifierTests
{
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void AccountId_NonPositive_RejectsValue(long value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AccountId(value));
    }

    [Fact]
    public void Deserialize_LargestAccountId_RetainsExactValue()
    {
        var id = JsonSerializer.Deserialize<AccountId>("9223372036854775807");

        Assert.Equal(long.MaxValue, id.Value);
    }

    [Fact]
    public void CheckoutId_EmptyUuid_RejectsValue()
    {
        Assert.Throws<ArgumentException>(() => new CheckoutId(Guid.Empty));
    }

    [Fact]
    public void SkuId_BlankSku_RejectsValue()
    {
        Assert.Throws<ArgumentException>(() => new SkuId(" "));
    }
}
