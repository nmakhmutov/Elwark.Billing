using Billing.Domain.Extensions;

namespace Billing.Domain.Tests.Extensions;

public sealed class StringExtensionsTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(" \t", true)]
    [InlineData("a", false)]
    public void IsEmpty_NullBlankOrText_ReturnsExpectedValue(string? value, bool expected)
    {
        var result = value.IsEmpty;

        Assert.Equal(expected, result);
    }
}
