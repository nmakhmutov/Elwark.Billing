namespace Billing.Application.Receipts.ListReceipts;

public sealed record ReceiptPage(IReadOnlyList<PurchaseReceipt> Items, ReceiptCursor? Next);
