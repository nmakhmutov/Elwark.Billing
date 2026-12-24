using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public readonly record struct Country
{
    private const int Length = 2;

    private readonly string? _value;

    public Country(string value)
    {
        if (!IsValid(value))
            throw new ArgumentException("A country is two upper-case Latin letters.", nameof(value));

        _value = value;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public static bool TryParse(string? value, out Country country)
    {
        country = IsValid(value) ? new Country(value) : default;

        return !country.IsEmpty;
    }

    public override string ToString() =>
        Value;

    private static bool IsValid([NotNullWhen(true)] string? value) =>
        value is { Length: Length } && value.All(char.IsAsciiLetterUpper);
}
