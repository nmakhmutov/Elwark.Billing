using Billing.Domain.Checkouts;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class IdempotencyKeyConverter()
    : ValueConverter<IdempotencyKey, string>(value => value.Value, value => new IdempotencyKey(value));
