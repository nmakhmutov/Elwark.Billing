using Billing.Domain;

namespace Billing.Infrastructure.Persistence;

internal sealed record PurchaseCompletedPayload(
    EventId EventId,
    OrderId OrderId,
    AccountId AccountId,
    SkuId Sku,
    BillingAttribute[] Attributes,
    long AmountMinor,
    string Currency,
    DateTimeOffset OccurredAt
) : IBillingEventPayload;
