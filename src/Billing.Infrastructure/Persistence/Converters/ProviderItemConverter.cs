using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ProviderItemConverter()
    : ValueConverter<ProviderItem, string>(value => value.Value, value => new ProviderItem(value));
