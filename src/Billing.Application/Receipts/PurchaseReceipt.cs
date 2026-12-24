using Billing.Domain;

namespace Billing.Application.Receipts;

public sealed record PurchaseReceipt(OrderId Id, SkuId Sku, Money Price, DateTimeOffset PurchasedAt, bool Reversed);
