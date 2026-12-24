using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ProviderOrderIdConverter()
    : ValueConverter<ProviderOrderId, string>(id => id.Value, value => new ProviderOrderId(value));
