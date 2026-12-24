using System.Collections.Immutable;
using Billing.Domain;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class CurrencyArrayComparer()
    : ValueComparer<ImmutableArray<Currency>>(
        (left, right) => left.SequenceEqual(right),
        currencies => currencies.Aggregate(0, (hash, currency) => HashCode.Combine(hash, currency)),
        currencies => currencies
    );
