namespace Billing.Domain.Tests.Values;

public sealed class ProviderEventIdTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("evt_1-paid")]
    public void TryParse_PrintableValue_ReturnsTheIdentifier(string value)
    {
        var parsed = ProviderEventId.TryParse(value, out var id);

        Assert.True(parsed);
        Assert.Equal(new ProviderEventId(value), id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("line\nbreak")]
    [InlineData("nul\0byte")]
    public void TryParse_BlankOrControlCharacters_ReturnsFalse(string? value)
    {
        var parsed = ProviderEventId.TryParse(value, out var id);

        Assert.False(parsed);
        Assert.True(id.IsEmpty);
    }

    [Fact]
    public void TryParse_LongestValue_ReturnsTrue()
    {
        var value = new string('a', ProviderEventId.MaximumLength);

        var parsed = ProviderEventId.TryParse(value, out _);

        Assert.True(parsed);
    }

    [Fact]
    public void TryParse_OverLongValue_ReturnsFalse()
    {
        var value = new string('a', ProviderEventId.MaximumLength + 1);

        var parsed = ProviderEventId.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Fact]
    public void Constructor_InvalidValue_Throws()
    {
        Action create = () => _ = new ProviderEventId("");

        Assert.Throws<ArgumentException>(create);
    }
}
