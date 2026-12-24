using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Billing.Application;

namespace Elwark.Contracts.Common.V1;

public sealed partial class PageRequest
{
    private const string TokenField = "page.token";
    private const int MaximumDigits = 7;
    private const int MaximumTokenLength = 10;

    public static string NextToken(int offset) =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(offset.ToString(CultureInfo.InvariantCulture)));

    public static PageWindow ToDomain(PageRequest? page)
    {
        var requested = page ?? new PageRequest();
        var limit = requested.Limit <= 0
            ? PageWindow.DefaultLimit
            : Math.Min(requested.Limit, PageWindow.MaximumLimit);
        if (!requested.HasToken)
            return new PageWindow(0, limit);

        return TryReadOffset(requested.Token) is { } offset
            ? new PageWindow(offset, limit)
            : throw TokenField.ToInvalidArgument();
    }

    private static int? TryReadOffset(string token)
    {
        if (token.Length > MaximumTokenLength)
            return null;

        Span<byte> buffer = stackalloc byte[Base64Url.GetMaxDecodedLength(token.Length)];
        if (Base64Url.DecodeFromChars(token, buffer, out _, out var written) != OperationStatus.Done
            || written is 0 or > MaximumDigits)
            return null;

        if (!int.TryParse(buffer[..written], NumberStyles.None, CultureInfo.InvariantCulture, out var offset))
            return null;

        return offset <= PageWindow.MaximumOffset ? offset : null;
    }
}
