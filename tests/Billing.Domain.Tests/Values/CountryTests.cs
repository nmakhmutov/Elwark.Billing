namespace Billing.Domain.Tests.Values;

public sealed class CountryTests
{
    [Theory]
    [InlineData("DE")]
    public void TryParse_ValidCode_ReturnsIt(string value)
    {
        var parsed = Country.TryParse(value, out var result);

        Assert.True(parsed);
        Assert.Equal(value, result.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("D")]
    [InlineData("DEU")]
    [InlineData("de")]
    [InlineData("D1")]
    [InlineData("D ")]
    [InlineData("D\0")]
    [InlineData("D\n")]
    [InlineData("ДE")]
    [InlineData("ＤE")]
    public void TryParse_InvalidCode_ReturnsFalse(string? value)
    {
        var parsed = Country.TryParse(value, out var result);

        Assert.False(parsed);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Constructor_InvalidCode_Throws()
    {
        Func<object> create = () => new Country("D");

        Assert.Throws<ArgumentException>(create);
    }
}
