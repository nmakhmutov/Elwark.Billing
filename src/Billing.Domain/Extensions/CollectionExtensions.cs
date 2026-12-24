using System.Diagnostics.CodeAnalysis;

namespace Billing.Domain.Extensions;

public static class CollectionExtensions
{
    extension<T>([NotNullWhen(false)] IEnumerable<T>? values)
    {
        public bool IsEmpty =>
            values is null || (values is IReadOnlyCollection<T> collection ? collection.Count == 0 : !values.Any());
    }

    extension<T>([NotNullWhen(true)] IEnumerable<T>? values)
    {
        public bool IsNotEmpty => !values.IsEmpty;
    }
}
