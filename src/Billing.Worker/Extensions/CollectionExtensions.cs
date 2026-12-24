using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Billing.Worker.Extensions;

internal static class CollectionExtensions
{
    extension([NotNullWhen(false)] ICollection? values)
    {
        internal bool IsEmpty =>
            values is null or { Count: 0 };
    }

    extension([NotNullWhen(true)] ICollection? values)
    {
        internal bool IsNotEmpty =>
            !values.IsEmpty;
    }
}
