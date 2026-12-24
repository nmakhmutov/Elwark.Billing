using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public readonly record struct ProviderItem
{
    public const int MaximumLength = 256;

    private readonly string? _value;

    public ProviderItem(string value)
    {
        if (!IsValid(value))
            throw new ArgumentException("The provider item is invalid.", nameof(value));

        _value = value;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public static bool TryParse(string? value, out ProviderItem item)
    {
        item = IsValid(value) ? new ProviderItem(value) : default;

        return !item.IsEmpty;
    }

    public override string ToString() =>
        Value;

    private static bool IsValid([NotNullWhen(true)] string? value) =>
        value.IsNotEmpty && value.Length <= MaximumLength && !value.Any(char.IsControl);
}
