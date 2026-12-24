namespace Billing.Application.Delivery;

public sealed record ClaimedBillingEvents(
    IReadOnlyList<ClaimedBillingEvent> Readable,
    IReadOnlyList<UnreadableBillingEvent> Unreadable
);
