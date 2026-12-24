using Billing.Application.Receipts.GetReceipt;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class GetReceiptRequest
{
    internal GetReceiptQuery ToQuery() =>
        new(Common.V1.AccountId.ToDomain(AccountId), V1.ReceiptId.ToDomain(ReceiptId));
}
