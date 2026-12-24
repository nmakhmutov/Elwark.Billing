using Billing.Application.Receipts;
using Google.Protobuf.WellKnownTypes;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class Receipt
{
    internal static Receipt From(PurchaseReceipt receipt) =>
        new()
        {
            ReceiptId = V1.ReceiptId.From(receipt.Id),
            Sku = SkuId.From(receipt.Sku),
            AmountMinor = receipt.Price.MinorUnits,
            Currency = receipt.Price.Currency.Value,
            PurchasedAt = Timestamp.FromDateTimeOffset(receipt.PurchasedAt),
            Reversed = receipt.Reversed
        };
}
