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
    private const int IdTokenBytes = 16;
    private const int IdTokenLength = 22;

    public static string NextToken(int offset) =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(offset.ToString(CultureInfo.InvariantCulture)));

    internal static string? NextTokenAfter(PageWindow window)
    {
        var offset = window.Offset + window.Limit;

        return offset <= PageWindow.MaximumOffset ? NextToken(offset) : null;
    }

    internal static string NextTokenAfter(Guid last) =>
        Base64Url.EncodeToString(last.ToByteArray(true));

    internal static Guid? ToCursor(PageRequest? page)
    {
        if (page is not { HasToken: true })
            return null;

        return TryReadId(page.Token) ?? throw TokenField.ToInvalidArgument();
    }

    public static PageWindow ToDomain(PageRequest? page)
    {
        var requested = page ?? new PageRequest();
        var limit = ToLimit(requested);
        if (!requested.HasToken)
            return new PageWindow(0, limit);

        return TryReadOffset(requested.Token) is { } offset
            ? new PageWindow(offset, limit)
            : throw TokenField.ToInvalidArgument();
    }

    public static int ToLimit(PageRequest? page) =>
        page is { Limit: > 0 }
            ? Math.Min(page.Limit, PageWindow.MaximumLimit)
            : PageWindow.DefaultLimit;

    private static Guid? TryReadId(string token)
    {
        if (token.Length != IdTokenLength)
            return null;

        Span<byte> buffer = stackalloc byte[IdTokenBytes];
        if (Base64Url.DecodeFromChars(token, buffer, out _, out var written) != OperationStatus.Done
            || written != IdTokenBytes)
            return null;

        var id = new Guid(buffer, true);

        return id == Guid.Empty ? null : id;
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
