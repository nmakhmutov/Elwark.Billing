using System.Text.Json.Serialization;

namespace Billing.Infrastructure.Providers;

internal sealed record FakeWebhookMessage(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("order_id")] string? OrderId,
    [property: JsonPropertyName("checkout_id")] Guid? CheckoutId,
    [property: JsonPropertyName("item_id")] string? ItemId,
    [property: JsonPropertyName("amount_minor")] long? AmountMinor,
    [property: JsonPropertyName("currency")] string? Currency
);
