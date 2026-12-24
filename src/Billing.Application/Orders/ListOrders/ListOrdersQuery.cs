using Billing.Domain;
using Mediator;

namespace Billing.Application.Orders.ListOrders;

public sealed record ListOrdersQuery(OrderId? After, int Limit) : IQuery<Result<PagedList<OrderDetails>>>;

internal sealed class ListOrdersQueryHandler(IOrderLedgerReader orders)
    : IQueryHandler<ListOrdersQuery, Result<PagedList<OrderDetails>>>
{
    public async ValueTask<Result<PagedList<OrderDetails>>> Handle(
        ListOrdersQuery query,
        CancellationToken cancellationToken
    )
    {
        var items = await orders.ListAsync(query.After, query.Limit + 1, cancellationToken);

        return new Success<PagedList<OrderDetails>>(PagedList<OrderDetails>.From(items, query.Limit));
    }
}
