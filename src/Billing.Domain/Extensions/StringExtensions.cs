using System.Diagnostics.CodeAnalysis;

namespace Billing.Domain.Extensions;

public static class StringExtensions
{
    extension([NotNullWhen(false)] string? value)
    {
        public bool IsEmpty => string.IsNullOrWhiteSpace(value);
    }

    extension([NotNullWhen(true)] string? value)
    {
        public bool IsNotEmpty => !value.IsEmpty;
    }
}
