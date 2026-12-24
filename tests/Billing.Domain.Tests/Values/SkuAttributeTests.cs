namespace Billing.Domain.Tests.Values;

public sealed class SkuAttributeTests
{
    private const string Key = "seats";
    private const char Filler = 'a';

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("1")]
    public void Constructor_AllowedValue_KeepsIt(string value)
    {
        var attribute = new SkuAttribute(Key, value);

        Assert.Equal(value, attribute.Value);
    }

    [Fact]
    public void Constructor_MaximumLengths_KeepsBoth()
    {
        var key = new string(Filler, SkuAttribute.MaximumKeyLength);
        var value = new string(Filler, SkuAttribute.MaximumValueLength);

        var attribute = new SkuAttribute(key, value);

        Assert.Equal((key, value), (attribute.Key, attribute.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    public void Constructor_InvalidKey_Throws(string key)
    {
        var create = () => new SkuAttribute(key, "1");

        Assert.Throws<ArgumentException>(create);
    }

    [Theory]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    [InlineData("a\u0085b")]
    public void Constructor_ControlCharacterInValue_Throws(string value)
    {
        var create = () => new SkuAttribute(Key, value);

        Assert.Throws<ArgumentException>(create);
    }

    [Fact]
    public void Constructor_OverlongKey_Throws()
    {
        var create = () => new SkuAttribute(new string(Filler, SkuAttribute.MaximumKeyLength + 1), "1");

        Assert.Throws<ArgumentException>(create);
    }

    [Fact]
    public void Constructor_OverlongValue_Throws()
    {
        var create = () => new SkuAttribute(Key, new string(Filler, SkuAttribute.MaximumValueLength + 1));

        Assert.Throws<ArgumentException>(create);
    }
}
