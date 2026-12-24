namespace Billing.Application.Providers;

public sealed record PaymentWebhookDelivery(
    IReadOnlyDictionary<string, string> Headers,
    ReadOnlyMemory<byte> Body
);
