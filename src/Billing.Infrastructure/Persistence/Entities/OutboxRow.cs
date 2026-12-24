using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using Billing.Application.Delivery;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.Orders.Events;
using EventId = Billing.Domain.EventId;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class OutboxRow
{
    private static readonly FrozenDictionary<Type, string> Codes =
        JsonSerializerOptions.Default.GetTypeInfo(typeof(IBillingEventPayload))
            .PolymorphismOptions!.DerivedTypes
            .ToFrozenDictionary(derived => derived.DerivedType, derived => (string)derived.TypeDiscriminator!);

    private OutboxRow()
    {
    }

    public EventId Id { get; private set; }

    public ProductId ProductId { get; private set; }

    public OrderId OrderId { get; private set; }

    public string EventType { get; private set; } = null!;

    public IBillingEventPayload Payload { get; private set; } = null!;

    public DateTimeOffset OccurredAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public long Sequence { get; private set; }

    public LeaseId? LeaseId { get; private set; }

    public BillingEvent ToEvent()
    {
        if (Payload is null
            || Codes.GetValueOrDefault(Payload.GetType()) != EventType
            || Payload.EventId != Id
            || Payload.OrderId != OrderId)
            throw new InvalidOperationException("The stored billing event does not match its row.");

        return Payload switch
        {
            PurchaseCompletedPayload completed => new BillingEvent.PurchaseCompleted(
                completed.EventId,
                completed.OrderId,
                completed.AccountId,
                completed.Sku,
                completed.Attributes
                    .Select(attribute => new SkuAttribute(attribute.Key, attribute.Value))
                    .ToImmutableArray(),
                new Money(completed.AmountMinor, new Currency(completed.Currency)),
                completed.OccurredAt
            ),
            PurchaseReversedPayload reversed => new BillingEvent.PurchaseReversed(
                reversed.EventId,
                reversed.OrderId,
                reversed.Reason,
                reversed.OccurredAt
            ),
            _ => throw new InvalidOperationException("Unsupported billing event payload.")
        };
    }

    public static OutboxRow From(Order order, OrderEvent fact)
    {
        IBillingEventPayload payload = fact switch
        {
            OrderEvent.PurchaseCompleted completed => new PurchaseCompletedPayload(
                EventId.New(),
                completed.OrderId,
                completed.AccountId,
                completed.Sku,
                completed.Attributes.Items
                    .Select(attribute => new BillingAttribute(attribute.Key, attribute.Value))
                    .ToArray(),
                completed.Price.MinorUnits,
                completed.Price.Currency.ToString(),
                completed.OccurredAt
            ),
            OrderEvent.PurchaseReversed reversed => new PurchaseReversedPayload(
                EventId.New(),
                reversed.OrderId,
                reversed.Reason,
                reversed.OccurredAt
            )
        };

        return From(order.ProductId, payload, payload.OccurredAt);
    }

    public static OutboxRow From(ProductId productId, IBillingEventPayload payload, DateTimeOffset nextAttemptAt)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var type = Codes.GetValueOrDefault(payload.GetType())
            ?? throw new ArgumentException("Unsupported billing event payload.", nameof(payload));

        return new OutboxRow
        {
            Id = payload.EventId,
            ProductId = productId,
            OrderId = payload.OrderId,
            EventType = type,
            Payload = payload,
            OccurredAt = payload.OccurredAt,
            NextAttemptAt = nextAttemptAt
        };
    }
}
