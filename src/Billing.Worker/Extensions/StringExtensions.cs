using System.Diagnostics.CodeAnalysis;

namespace Billing.Worker.Extensions;

internal static class StringExtensions
{
    extension([NotNullWhen(false)] string? value)
    {
        internal bool IsEmpty =>
            string.IsNullOrWhiteSpace(value);
    }

    extension([NotNullWhen(true)] string? value)
    {
        internal bool IsNotEmpty =>
            !value.IsEmpty;
    }
}
