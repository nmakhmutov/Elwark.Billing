using System.Text.Json.Serialization;
using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(PurchaseCompletedPayload), "purchase_completed")]
[JsonDerivedType(typeof(PurchaseReversedPayload), "purchase_reversed")]
internal interface IBillingEventPayload
{
    EventId EventId { get; }

    OrderId OrderId { get; }

    DateTimeOffset OccurredAt { get; }
}
