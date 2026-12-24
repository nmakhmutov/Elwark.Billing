namespace Billing.Domain.Tests.Values;

public sealed class SkuAttributesTests
{
    [Fact]
    public void Constructor_UnorderedItems_OrdersByKey()
    {
        var attributes = new SkuAttributes([new SkuAttribute("seats", "1"), new SkuAttribute("major", "2")]);

        var keys = attributes.Items.Select(item => item.Key);

        Assert.Equal(["major", "seats"], keys);
    }

    [Fact]
    public void Constructor_MaximumCount_KeepsEveryItem()
    {
        var items = Items(SkuAttributes.MaximumCount);

        var attributes = new SkuAttributes(items);

        Assert.Equal(SkuAttributes.MaximumCount, attributes.Items.Count);
    }

    [Fact]
    public void Constructor_OverTheMaximumCount_Throws()
    {
        var items = Items(SkuAttributes.MaximumCount + 1);

        var create = () => new SkuAttributes(items);

        Assert.Throws<ArgumentException>(create);
    }

    [Fact]
    public void Constructor_RepeatedKey_Throws()
    {
        var create = () => new SkuAttributes([new SkuAttribute("seats", "1"), new SkuAttribute("seats", "2")]);

        Assert.Throws<ArgumentException>(create);
    }

    private static SkuAttribute[] Items(int count) =>
        Enumerable.Range(0, count)
            .Select(index => new SkuAttribute($"key-{index}", "value"))
            .ToArray();
}
