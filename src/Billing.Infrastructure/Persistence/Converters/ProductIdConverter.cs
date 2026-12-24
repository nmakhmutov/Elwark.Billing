using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ProductIdConverter()
    : ValueConverter<ProductId, string>(id => id.Value, value => new ProductId(value));
