using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class CheckoutIdConverter()
    : ValueConverter<CheckoutId, Guid>(id => id.Value, value => new CheckoutId(value));
