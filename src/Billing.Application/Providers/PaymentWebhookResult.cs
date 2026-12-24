using Billing.Application.Payments;

namespace Billing.Application.Providers;

public closed record PaymentWebhookResult
{
    public sealed record Verified(PaymentNotification Notification) : PaymentWebhookResult
    {
        public static Verified Create(PaymentNotification notification) =>
            new(notification);
    }

    public sealed record Unauthenticated : PaymentWebhookResult;

    public sealed record Malformed : PaymentWebhookResult;
}
