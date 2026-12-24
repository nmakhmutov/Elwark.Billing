using Billing.Domain.Checkouts;

namespace Billing.Domain.Tests.Values;

public sealed class IdempotencyKeyTests
{
    private const char Filler = 'a';

    [Theory]
    [InlineData("a")]
    [InlineData("with inner space")]
    [InlineData("ключ-1")]
    public void TryParse_ValidText_KeepsIt(string value)
    {
        var parsed = IdempotencyKey.TryParse(value, out var result);

        Assert.True(parsed);
        Assert.Equal(value, result.Value);
    }

    [Fact]
    public void TryParse_MaximumLength_ReturnsTrue()
    {
        var value = new string(Filler, IdempotencyKey.MaximumLength);

        var parsed = IdempotencyKey.TryParse(value, out _);

        Assert.True(parsed);
    }

    [Fact]
    public void TryParse_OverTheMaximumLength_ReturnsFalse()
    {
        var value = new string(Filler, IdempotencyKey.MaximumLength + 1);

        var parsed = IdempotencyKey.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    [InlineData("a\u007fb")]
    [InlineData("a\u0085b")]
    public void TryParse_BlankOrControlText_ReturnsFalse(string? value)
    {
        var parsed = IdempotencyKey.TryParse(value, out var result);

        Assert.False(parsed);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void Constructor_InvalidText_Throws()
    {
        Func<object> create = () => new IdempotencyKey("a\0b");

        Assert.Throws<ArgumentException>(create);
    }
}
