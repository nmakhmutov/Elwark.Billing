using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class PriceIdConverter() : ValueConverter<PriceId, Guid>(id => id.Value, value => new PriceId(value));
