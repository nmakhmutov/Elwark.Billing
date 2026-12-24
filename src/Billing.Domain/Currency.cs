using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public readonly record struct Currency
{
    private const int Length = 3;
    private const int DefaultMinorUnitDigits = 2;

    private readonly string? _value;

    public Currency(string value)
    {
        if (!IsValid(value))
            throw new ArgumentException("A currency is three upper-case Latin letters.", nameof(value));

        _value = value;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public int MinorUnitDigits =>
        Value switch
        {
            "BIF" or "CLP" or "DJF" or "GNF" or "ISK" or "JPY" or "KMF" or "KRW" or "PYG" or "RWF" or "UGX" or "UYI"
                or "VND" or "VUV" or "XAF" or "XOF" or "XPF" => 0,
            "BHD" or "IQD" or "JOD" or "KWD" or "LYD" or "OMR" or "TND" => 3,
            "CLF" or "UYW" => 4,
            _ => DefaultMinorUnitDigits
        };

    public static bool TryParse(string? value, out Currency currency)
    {
        currency = IsValid(value) ? new Currency(value) : default;

        return !currency.IsEmpty;
    }

    public override string ToString() =>
        Value;

    private static bool IsValid([NotNullWhen(true)] string? value) =>
        value is { Length: Length } && value.All(char.IsAsciiLetterUpper);
}
