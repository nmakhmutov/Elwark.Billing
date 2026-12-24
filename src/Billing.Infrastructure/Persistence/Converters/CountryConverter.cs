using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class CountryConverter()
    : ValueConverter<Country, string>(value => value.Value, value => new Country(value));
