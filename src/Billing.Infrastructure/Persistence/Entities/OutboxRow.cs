using System.Collections.Frozen;
using System.Text.Json;
using Billing.Domain;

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
