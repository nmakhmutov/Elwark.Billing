using Billing.Domain;

namespace Billing.Application.Payments;

public sealed record RecordedReversal(EventId Id, PaymentNotification.Reversed Notification);
