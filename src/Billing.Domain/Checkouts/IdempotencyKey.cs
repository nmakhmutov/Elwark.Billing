using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain.Checkouts;

public readonly record struct IdempotencyKey
{
    public const int MaximumLength = 128;

    private readonly string? _value;

    public IdempotencyKey(string value)
    {
        if (!IsValid(value))
            throw new ArgumentException("The idempotency key is invalid.", nameof(value));

        _value = value;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public static bool TryParse(string? value, out IdempotencyKey key)
    {
        key = IsValid(value) ? new IdempotencyKey(value) : default;

        return !key.IsEmpty;
    }

    public override string ToString() =>
        Value;

    private static bool IsValid([NotNullWhen(true)] string? value) =>
        value.IsNotEmpty && value.Length <= MaximumLength && !value.Any(char.IsControl);
}
