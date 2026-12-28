using System.Globalization;
using System.Text.RegularExpressions;
using Billing.Domain.Extensions;

namespace Billing.Domain.Orders;

public sealed partial class ManualRefundReason
{
    public const int MaxLength = 200;

    private ManualRefundReason(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? value, out ManualRefundReason? reason)
    {
        reason = value is { Length: <= MaxLength }
            && value.IsNotEmpty
            && !value.Contains('@')
            && !value.Any(char.IsControl)
            && !value.Contains('\u2028')
            && !value.Contains('\u2029')
            ? new ManualRefundReason(value)
            : null;

        return reason is not null;
    }

    internal ManualRefundReason WithoutBuyer(AccountId buyer)
    {
        var number = buyer.Value.ToString(CultureInfo.InvariantCulture);
        var cleaned = Numbers().Replace(Value, match => match.Value.TrimStart('0') == number ? "#" : match.Value);

        return cleaned == Value ? this : new ManualRefundReason(cleaned);
    }

    [GeneratedRegex("[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();

    public override string ToString() => nameof(ManualRefundReason);
}
