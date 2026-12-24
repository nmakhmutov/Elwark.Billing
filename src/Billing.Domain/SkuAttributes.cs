using System.Text.Json.Serialization;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public sealed class SkuAttributes : IEquatable<SkuAttributes>
{
    public const int MaximumCount = 32;

    [JsonConstructor]
    public SkuAttributes(IReadOnlyList<SkuAttribute> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var copy = items
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .ToArray();
        if (copy.Length > MaximumCount)
            throw new ArgumentException("There are too many attributes.", nameof(items));

        var keys = copy
            .Select(item => item.Key)
            .Distinct(StringComparer.Ordinal)
            .Count();
        if (keys != copy.Length)
            throw new ArgumentException("Attribute keys must be unique.", nameof(items));

        Items = Array.AsReadOnly(copy);
    }

    public static SkuAttributes None { get; } = new([]);

    public IReadOnlyList<SkuAttribute> Items { get; }

    public bool Equals(SkuAttributes? other) =>
        other is not null && Items.SequenceEqual(other.Items);

    public override bool Equals(object? obj) =>
        Equals(obj as SkuAttributes);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in Items)
            hash.Add(item);

        return hash.ToHashCode();
    }
}
