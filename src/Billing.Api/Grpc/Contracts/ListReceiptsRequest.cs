using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using Billing.Application.Receipts;
using Billing.Application.Receipts.ListReceipts;
using Elwark.Contracts.Common.V1;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class ListReceiptsRequest
{
    private const string TokenField = "page.token";
    private const int TokenBytes = 24;
    private const int TokenLength = 32;

    internal static string NextToken(ReceiptCursor cursor)
    {
        Span<byte> buffer = stackalloc byte[TokenBytes];
        BinaryPrimitives.WriteInt64BigEndian(buffer, cursor.PurchasedAt.UtcTicks);
        cursor.Id.Value.TryWriteBytes(buffer[sizeof(long)..], true, out _);

        return Base64Url.EncodeToString(buffer);
    }

    internal ListReceiptsQuery ToQuery() =>
        new(Common.V1.AccountId.ToDomain(AccountId), ToCursor(), PageRequest.ToLimit(Page));

    private ReceiptCursor? ToCursor()
    {
        if (Page is not { HasToken: true })
            return null;

        return TryReadCursor(Page.Token) ?? throw TokenField.ToInvalidArgument();
    }

    private static ReceiptCursor? TryReadCursor(string token)
    {
        if (token.Length != TokenLength)
            return null;

        Span<byte> buffer = stackalloc byte[TokenBytes];
        if (Base64Url.DecodeFromChars(token, buffer, out _, out var written) != OperationStatus.Done
            || written != TokenBytes)
            return null;

        var ticks = BinaryPrimitives.ReadInt64BigEndian(buffer);
        var id = new Guid(buffer[sizeof(long)..], true);
        if (ticks < 0 || ticks > DateTimeOffset.MaxValue.UtcTicks || id == Guid.Empty)
            return null;

        return new ReceiptCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new DomainOrderId(id));
    }
}
