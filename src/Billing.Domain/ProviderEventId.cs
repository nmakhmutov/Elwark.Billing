using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public readonly record struct ProviderEventId
{
    public const int MaximumLength = 256;

    private readonly string? _value;

    public ProviderEventId(string value)
    {
        if (!IsValid(value))
            throw new ArgumentException("The provider event identifier is invalid.", nameof(value));

        _value = value;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public static bool TryParse(string? value, out ProviderEventId id)
    {
        id = IsValid(value) ? new ProviderEventId(value) : default;

        return !id.IsEmpty;
    }

    public override string ToString() =>
        Value;

    private static bool IsValid([NotNullWhen(true)] string? value) =>
        value.IsNotEmpty && value.Length <= MaximumLength && !value.Any(char.IsControl);
}
