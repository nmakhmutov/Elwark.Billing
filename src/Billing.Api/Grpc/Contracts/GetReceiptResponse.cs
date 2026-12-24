using Billing.Application.Receipts;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class GetReceiptResponse
{
    internal static GetReceiptResponse From(PurchaseReceipt receipt) =>
        new() { Receipt = V1.Receipt.From(receipt) };
}
