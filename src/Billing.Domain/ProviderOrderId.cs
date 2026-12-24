using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public readonly record struct ProviderOrderId
{
    public const int MaximumLength = 256;

    private readonly string? _value;

    public ProviderOrderId(string value)
    {
        if (!IsValid(value))
            throw new ArgumentException("The provider order identifier is invalid.", nameof(value));

        _value = value;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public static bool TryParse(string? value, out ProviderOrderId id)
    {
        id = IsValid(value) ? new ProviderOrderId(value) : default;

        return !id.IsEmpty;
    }

    public override string ToString() =>
        Value;

    private static bool IsValid([NotNullWhen(true)] string? value) =>
        value.IsNotEmpty && value.Length <= MaximumLength && !value.Any(char.IsControl);
}
