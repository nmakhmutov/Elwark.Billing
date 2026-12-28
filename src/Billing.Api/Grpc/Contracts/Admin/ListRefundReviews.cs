using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using Billing.Application;
using Billing.Application.Payments.ListRefundReviews;
using Billing.Application.Payments.RefundChecks;
using Elwark.Contracts.Common.V1;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListRefundReviewsRequest
{
    private const int CursorLength = 24;

    internal static string NextToken(RefundReviewItem last)
    {
        Span<byte> bytes = stackalloc byte[CursorLength];
        BinaryPrimitives.WriteInt64BigEndian(bytes, last.RequestedAt.UtcTicks);
        last.OrderId.Value.TryWriteBytes(bytes[sizeof(long)..], true, out _);

        return Base64Url.EncodeToString(bytes);
    }

    internal ListRefundReviewsQuery ToQuery() =>
        new(ToCursor(), PageRequest.ToLimit(Page));

    private RefundReviewCursor? ToCursor()
    {
        if (Page is not { HasToken: true })
            return null;

        Span<byte> bytes = stackalloc byte[CursorLength];
        if (Page.Token.Length != Base64Url.GetEncodedLength(CursorLength)
            || Base64Url.DecodeFromChars(Page.Token, bytes, out _, out var written) != OperationStatus.Done
            || written != CursorLength)
            throw "page.token".ToInvalidArgument();

        var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes);
        var id = new Guid(bytes[sizeof(long)..], true);
        if (id == Guid.Empty || ticks <= 0 || ticks > DateTimeOffset.MaxValue.Ticks
            || ticks % TimeSpan.TicksPerMicrosecond != 0)
            throw "page.token".ToInvalidArgument();

        return new RefundReviewCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new global::Billing.Domain.OrderId(id));
    }
}

public sealed partial class ListRefundReviewsResponse
{
    internal static ListRefundReviewsResponse From(PagedList<RefundReviewItem> page)
    {
        var response = new ListRefundReviewsResponse
        {
            Refunds = { page.Items.Select(RefundReview.From) }
        };
        if (page.HasMore)
            response.NextToken = ListRefundReviewsRequest.NextToken(page.Items[^1]);

        return response;
    }
}
