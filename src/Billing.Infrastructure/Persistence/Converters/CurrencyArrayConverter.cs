using System.Collections.Immutable;
using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class CurrencyArrayConverter()
    : ValueConverter<ImmutableArray<Currency>, string[]>(
        currencies => currencies.Select(currency => currency.Value).ToArray(),
        values => values.Select(value => new Currency(value)).ToImmutableArray()
    );
