using Billing.Application;
using Billing.Application.Orders;
using Billing.Application.Orders.ListPaymentEvents;
using Elwark.Contracts.Common.V1;
using DomainOrderId = Billing.Domain.OrderId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListPaymentEventsRequest
{
    internal ListPaymentEventsQuery ToQuery() =>
        new(Billing.V1.OrderId.ToDomain(OrderId), PageRequest.ToDomain(Page));
}

public sealed partial class ListPaymentEventsResponse
{
    internal static ListPaymentEventsResponse From(
        PagedList<PaymentEventDetails> page,
        DomainOrderId order,
        PageWindow window
    )
    {
        var response = new ListPaymentEventsResponse
        {
            Events = { page.Items.Select(item => PaymentEvent.From(item, order)) }
        };
        if (page.HasMore && PageRequest.NextTokenAfter(window) is { } token)
            response.NextToken = token;

        return response;
    }
}
