using Billing.Domain;
using Mediator;

namespace Billing.Application.Receipts.ListReceipts;

public sealed record ListReceiptsQuery(AccountId AccountId, ReceiptCursor? After, int Limit)
    : IQuery<Result<ReceiptPage>>;

internal sealed class ListReceiptsQueryHandler(IReceiptReader receipts)
    : IQueryHandler<ListReceiptsQuery, Result<ReceiptPage>>
{
    public async ValueTask<Result<ReceiptPage>> Handle(
        ListReceiptsQuery query,
        CancellationToken cancellationToken
    )
    {
        var entries = await receipts.ListAsync(query.AccountId, query.After, query.Limit + 1, cancellationToken);
        var items = entries
            .Take(query.Limit)
            .ToArray();
        var next = entries.Count > query.Limit
            ? new ReceiptCursor(items[^1].PurchasedAt, items[^1].Id)
            : null;

        return new Success<ReceiptPage>(new ReceiptPage(items, next));
    }
}
