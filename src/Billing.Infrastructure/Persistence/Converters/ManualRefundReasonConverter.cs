using Billing.Domain.Orders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class ManualRefundReasonConverter()
    : ValueConverter<ManualRefundReason, string>(reason => reason.Value, value => Parse(value))
{
    private static ManualRefundReason Parse(string value) =>
        ManualRefundReason.TryCreate(value, out var reason)
            ? reason!
            : throw new ArgumentException("Invalid manual refund reason.", nameof(value));
}
