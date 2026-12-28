using Billing.Domain.Orders;

namespace Billing.Domain.Tests.Orders;

public sealed class ManualRefundReasonTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    [InlineData("person@example.test")]
    [InlineData("line\nfeed")]
    [InlineData("line\u2028feed")]
    [InlineData("line\u2029feed")]
    public void TryCreate_InvalidReason_RejectsWithoutExposure(string? value)
    {
        var accepted = ManualRefundReason.TryCreate(value, out var reason);

        Assert.False(accepted);
        Assert.Null(reason);
    }

    [Fact]
    public void TryCreate_TooLong_Rejects()
    {
        var value = new string('x', ManualRefundReason.MaxLength + 1);

        var accepted = ManualRefundReason.TryCreate(value, out var reason);

        Assert.False(accepted);
        Assert.Null(reason);
    }

    [Fact]
    public void TryCreate_MaxLengthWithSpaces_PreservesExactReason()
    {
        var value = " " + new string('x', ManualRefundReason.MaxLength - 2) + " ";

        var accepted = ManualRefundReason.TryCreate(value, out var reason);

        Assert.True(accepted);
        Assert.Equal(value, reason!.Value);
        Assert.DoesNotContain(value, reason.ToString(), StringComparison.Ordinal);
    }
}
