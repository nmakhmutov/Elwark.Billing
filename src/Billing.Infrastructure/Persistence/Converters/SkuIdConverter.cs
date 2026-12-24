using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class SkuIdConverter() : ValueConverter<SkuId, string>(id => id.Value, value => new SkuId(value));
