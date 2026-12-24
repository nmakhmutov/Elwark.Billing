using Billing.Domain;

namespace Billing.Application.Receipts;

public interface IReceiptReader
{
    Task<IReadOnlyList<PurchaseReceipt>> ListAsync(
        AccountId accountId,
        ReceiptCursor? after,
        int count,
        CancellationToken cancellationToken
    );

    Task<PurchaseReceipt?> FindAsync(AccountId accountId, OrderId id, CancellationToken cancellationToken);
}
