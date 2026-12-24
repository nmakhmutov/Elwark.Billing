using Billing.Domain.Checkouts;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class HostedUrlConverter()
    : ValueConverter<HostedUrl, string>(value => value.Value, value => new HostedUrl(value));
