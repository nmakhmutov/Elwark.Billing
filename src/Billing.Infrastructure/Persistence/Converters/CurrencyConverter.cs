using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class CurrencyConverter()
    : ValueConverter<Currency, string>(value => value.Value, value => new Currency(value));
