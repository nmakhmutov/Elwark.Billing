using Billing.Domain.Extensions;

namespace Billing.Domain.Tests.Extensions;

public sealed class CollectionExtensionsTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(new int[0], true)]
    [InlineData(new[] { 1 }, false)]
    public void IsEmpty_NullOrFiniteSequence_ReturnsExpectedValue(int[]? values, bool expected)
    {
        var result = values.IsEmpty;

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(new int[0], false)]
    [InlineData(new[] { 1 }, true)]
    public void IsNotEmpty_NullOrFiniteSequence_ReturnsExpectedValue(int[]? values, bool expected)
    {
        var result = values.IsNotEmpty;

        Assert.Equal(expected, result);
    }

    [Fact]
    public void IsEmpty_LazySequenceWithFirstItem_DoesNotReadSecondItem()
    {
        var values = LazySequence();

        var result = values.IsEmpty;

        Assert.False(result);
    }

    [Fact]
    public void IsNotEmpty_LazySequenceWithFirstItem_DoesNotReadSecondItem()
    {
        var values = LazySequence();

        var result = values.IsNotEmpty;

        Assert.True(result);
    }

    private static IEnumerable<int> LazySequence()
    {
        yield return 1;
        throw new InvalidOperationException();
    }
}
