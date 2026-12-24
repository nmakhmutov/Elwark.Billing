namespace Billing.Domain.Tests.Values;

public sealed class CurrencyTests
{
    [Theory]
    [InlineData("EUR")]
    public void TryParse_ValidCode_ReturnsIt(string value)
    {
        var parsed = Currency.TryParse(value, out var result);

        Assert.True(parsed);
        Assert.Equal(value, result.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("eur")]
    [InlineData("E1R")]
    [InlineData("EU ")]
    [InlineData(" EUR")]
    [InlineData("E\0R")]
    [InlineData("E\nR")]
    [InlineData("ЕUR")]
    [InlineData("ＥUR")]
    public void TryParse_InvalidCode_ReturnsFalse(string? value)
    {
        var parsed = Currency.TryParse(value, out var result);

        Assert.False(parsed);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Constructor_InvalidCode_Throws()
    {
        Func<object> create = () => new Currency("EU");

        Assert.Throws<ArgumentException>(create);
    }
}
