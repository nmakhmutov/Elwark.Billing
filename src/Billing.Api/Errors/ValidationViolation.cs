using Billing.Application;
using Billing.Domain.Extensions;

namespace Billing.Api.Errors;

internal sealed record ValidationViolation(string Field, string Rule)
{
    internal static ValidationViolation From(ValidationError error) =>
        new(error.PropertyName, error.ErrorCode.IsEmpty ? "invalid" : error.ErrorCode);
}
