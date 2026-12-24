using Billing.Domain.Extensions;

namespace Billing.Domain;

public sealed record SkuAttribute
{
    public const int MaximumKeyLength = 64;
    public const int MaximumValueLength = 256;

    public SkuAttribute(string key, string value)
    {
        if (key.IsEmpty || key.Length > MaximumKeyLength || key.Any(char.IsControl))
            throw new ArgumentException("The attribute key is invalid.", nameof(key));

        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > MaximumValueLength || value.Any(char.IsControl))
            throw new ArgumentException("The attribute value is invalid.", nameof(value));

        Key = key;
        Value = value;
    }

    public string Key { get; }

    public string Value { get; }
}
