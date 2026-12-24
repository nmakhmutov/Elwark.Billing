using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ProviderEventIdConverter()
    : ValueConverter<ProviderEventId, string>(id => id.Value, value => new ProviderEventId(value));
