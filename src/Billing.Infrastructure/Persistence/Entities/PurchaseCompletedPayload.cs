using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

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
