using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ProviderIdConverter()
    : ValueConverter<ProviderId, string>(id => id.Value, value => new ProviderId(value));
