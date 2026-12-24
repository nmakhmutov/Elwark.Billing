using Billing.Application.Receipts.ListReceipts;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class ListReceiptsResponse
{
    internal static ListReceiptsResponse From(ReceiptPage page)
    {
        var response = new ListReceiptsResponse
        {
            Receipts = { page.Items.Select(Receipt.From) }
        };
        if (page.Next is { } next)
            response.NextToken = ListReceiptsRequest.NextToken(next);

        return response;
    }
}
