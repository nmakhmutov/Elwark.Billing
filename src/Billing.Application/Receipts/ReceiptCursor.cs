using Billing.Domain;

namespace Billing.Application.Receipts;

public sealed record ReceiptCursor(DateTimeOffset PurchasedAt, OrderId Id);
