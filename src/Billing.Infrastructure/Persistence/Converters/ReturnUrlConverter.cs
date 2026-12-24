using Billing.Domain.Checkouts;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ReturnUrlConverter()
    : ValueConverter<ReturnUrl, string>(value => value.Value, value => new ReturnUrl(value));
