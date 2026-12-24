using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeWebhook(IOptions<FakeWebhookOptions> options, TimeProvider clock) : IPaymentWebhook
{
    public const string TimestampHeader = "Fake-Timestamp";
    public const string SignatureHeader = "Fake-Signature";

    internal static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public ProviderId Id => PaymentProvider.Fake;

    public bool IsConfigured => options.Value.WebhookSecret.IsNotEmpty;

    public PaymentWebhookResult Verify(PaymentWebhookDelivery delivery)
    {
        if (!IsConfigured || !IsSigned(delivery))
            return new PaymentWebhookResult.Unauthenticated();

        var notification = Read(delivery.Body.Span);

        return notification is null
            ? new PaymentWebhookResult.Malformed()
            : PaymentWebhookResult.Verified.Create(notification);
    }

    private bool IsSigned(PaymentWebhookDelivery delivery)
    {
        if (!delivery.Headers.TryGetValue(TimestampHeader, out var timestamp)
            || !delivery.Headers.TryGetValue(SignatureHeader, out var signature)
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            return false;

        var age = clock.UtcNow.ToUnixTimeSeconds() - seconds;
        if (Math.Abs((double)age) > Tolerance.TotalSeconds)
            return false;

        var prefix = Encoding.UTF8.GetBytes($"{timestamp}.");
        byte[] signed = [.. prefix, .. delivery.Body.Span];
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Value.WebhookSecret), signed);
        var presented = new byte[expected.Length];
        var decoded = Convert.FromHexString(signature, presented, out var consumed, out var written);

        return decoded == System.Buffers.OperationStatus.Done
            && consumed == signature.Length
            && written == expected.Length
            && CryptographicOperations.FixedTimeEquals(presented, expected);
    }

    private static PaymentNotification? Read(ReadOnlySpan<byte> body)
    {
        FakeWebhookMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<FakeWebhookMessage>(body);
        }
        catch (JsonException)
        {
            return null;
        }

        if (message is null
            || !ProviderEventId.TryParse(message.Id, out var eventId)
            || !ProviderOrderId.TryParse(message.OrderId, out var orderId)
            || !Domain.Currency.TryParse(message.Currency, out var currency)
            || message.AmountMinor is not > 0
            || message.CheckoutId == Guid.Empty)
            return null;

        var amount = new Money(message.AmountMinor.Value, currency);
        CheckoutId? checkout = message.CheckoutId is { } id ? new CheckoutId(id) : null;
        ProviderItem? item = ProviderItem.TryParse(message.ItemId, out var parsed) ? parsed : null;
        if (message.ItemId is not null && item is null)
            return null;

        PaymentNotification? notification = (message.Type, checkout, item) switch
        {
            ("paid", { } paid, { } bought) =>
                PaymentNotification.Paid.Create(eventId, orderId, amount, paid, bought),
            ("declined", { } declined, _) =>
                PaymentNotification.Declined.Create(eventId, orderId, amount, declined, item),
            ("refunded", _, _) =>
                PaymentNotification.Reversed.Create(eventId, orderId, amount, checkout, ReversalReason.Refund),
            ("chargeback", _, _) =>
                PaymentNotification.Reversed.Create(eventId, orderId, amount, checkout, ReversalReason.Chargeback),
            _ => null
        };

        return notification;
    }
}
