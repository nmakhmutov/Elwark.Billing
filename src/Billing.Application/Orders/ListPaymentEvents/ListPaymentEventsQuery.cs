using Billing.Domain;
using Mediator;

namespace Billing.Application.Orders.ListPaymentEvents;

public sealed record ListPaymentEventsQuery(OrderId OrderId, PageWindow Page)
    : IQuery<Result<PagedList<PaymentEventDetails>>>;

internal sealed class ListPaymentEventsQueryHandler(IOrderLedgerReader orders)
    : IQueryHandler<ListPaymentEventsQuery, Result<PagedList<PaymentEventDetails>>>
{
    public async ValueTask<Result<PagedList<PaymentEventDetails>>> Handle(
        ListPaymentEventsQuery query,
        CancellationToken cancellationToken
    )
    {
        var order = await orders.FindAsync(query.OrderId, cancellationToken);
        if (order is null)
            return new Failure.OrderNotFound();

        var events = await orders.ListEventsAsync(
            order.ProviderId,
            order.ProviderOrderId,
            query.Page.Offset,
            query.Page.Limit + 1,
            cancellationToken
        );

        return new Success<PagedList<PaymentEventDetails>>(
            PagedList<PaymentEventDetails>.From(events, query.Page.Limit)
        );
    }
}
