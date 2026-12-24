using Billing.Domain;
using Mediator;

namespace Billing.Application.Orders.GetOrder;

public sealed record GetOrderQuery(OrderId OrderId) : IQuery<Result<OrderDetails>>;

internal sealed class GetOrderQueryHandler(IOrderLedgerReader orders)
    : IQueryHandler<GetOrderQuery, Result<OrderDetails>>
{
    public async ValueTask<Result<OrderDetails>> Handle(GetOrderQuery query, CancellationToken cancellationToken)
    {
        var order = await orders.FindAsync(query.OrderId, cancellationToken);

        return order is null
            ? new Failure.OrderNotFound()
            : new Success<OrderDetails>(order);
    }
}
