using Billing.Application;
using Billing.Application.Orders;
using Billing.Application.Orders.ListOrders;
using Elwark.Contracts.Common.V1;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListOrdersRequest
{
    internal static string NextToken(DomainOrderId last) =>
        PageRequest.NextTokenAfter(last.Value);

    internal ListOrdersQuery ToQuery() =>
        new(ToCursor(), PageRequest.ToLimit(Page));

    private DomainOrderId? ToCursor() =>
        PageRequest.ToCursor(Page) is { } id ? new DomainOrderId(id) : null;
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
