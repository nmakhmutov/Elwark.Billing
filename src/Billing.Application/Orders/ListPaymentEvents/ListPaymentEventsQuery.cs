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
        var events = await orders.ListEventsAsync(
            query.OrderId,
            query.Page.Offset,
            query.Page.Limit + 1,
            cancellationToken
        );

        if (events is null) return new Failure.OrderNotFound();

        return new Success<PagedList<PaymentEventDetails>>(
            PagedList<PaymentEventDetails>.From(events, query.Page.Limit)
        );
    }
}
