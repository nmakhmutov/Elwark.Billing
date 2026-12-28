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
    public void SkuId_BlankSku_RejectsValue()
    {
        Assert.Throws<ArgumentException>(() => new SkuId(" "));
    }
}
