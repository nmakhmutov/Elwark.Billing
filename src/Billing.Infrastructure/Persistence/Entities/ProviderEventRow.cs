using System.Text.Json;
using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class ProviderEventRow
{
    public EventId Id { get; private set; }

    public ProviderId ProviderId { get; private set; }

    public string ProviderEventId { get; private set; } = null!;

    public OrderId OrderId { get; private set; }

    public int Status { get; private set; }

    public JsonElement Payload { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }
}
