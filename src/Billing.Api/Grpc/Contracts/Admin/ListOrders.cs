using System.Buffers;
using System.Buffers.Text;
using Billing.Application;
using Billing.Application.Orders;
using Billing.Application.Orders.ListOrders;
using Elwark.Contracts.Common.V1;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListOrdersRequest
{
    private const string TokenField = "page.token";
    private const int TokenBytes = 16;
    private const int TokenLength = 22;

    internal static string NextToken(DomainOrderId last) =>
        Base64Url.EncodeToString(last.Value.ToByteArray(true));

    internal ListOrdersQuery ToQuery() =>
        new(ToCursor(), PageRequest.ToLimit(Page));

    private DomainOrderId? ToCursor()
    {
        if (Page is not { HasToken: true })
            return null;

        return TryReadCursor(Page.Token) ?? throw TokenField.ToInvalidArgument();
    }

    private static DomainOrderId? TryReadCursor(string token)
    {
        if (token.Length != TokenLength)
            return null;

        Span<byte> buffer = stackalloc byte[TokenBytes];
        if (Base64Url.DecodeFromChars(token, buffer, out _, out var written) != OperationStatus.Done
            || written != TokenBytes)
            return null;

        var id = new Guid(buffer, true);

        return id == Guid.Empty ? null : new DomainOrderId(id);
    }
}

public sealed partial class ListOrdersResponse
{
    internal static ListOrdersResponse From(PagedList<OrderDetails> page)
    {
        var response = new ListOrdersResponse
        {
            Orders = { page.Items.Select(Order.From) }
        };
        if (page.HasMore)
            response.NextToken = ListOrdersRequest.NextToken(page.Items[^1].Id);

        return response;
    }
}
