using Billing.Domain;
using Mediator;

namespace Billing.Application.Receipts.GetReceipt;

public sealed record GetReceiptQuery(AccountId AccountId, OrderId Id) : IQuery<Result<PurchaseReceipt>>;

internal sealed class GetReceiptQueryHandler(IReceiptReader receipts)
    : IQueryHandler<GetReceiptQuery, Result<PurchaseReceipt>>
{
    public async ValueTask<Result<PurchaseReceipt>> Handle(
        GetReceiptQuery query,
        CancellationToken cancellationToken
    )
    {
        var receipt = await receipts.FindAsync(query.AccountId, query.Id, cancellationToken);

        return receipt is null
            ? new Failure.ReceiptNotFound()
            : new Success<PurchaseReceipt>(receipt);
    }
}
