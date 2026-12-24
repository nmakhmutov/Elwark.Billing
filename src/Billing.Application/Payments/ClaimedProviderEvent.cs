using Billing.Domain;

namespace Billing.Application.Payments;

public sealed record ClaimedProviderEvent(
    EventId Id,
    ProviderId ProviderId,
    PaymentNotification Notification,
    int Attempts
);
