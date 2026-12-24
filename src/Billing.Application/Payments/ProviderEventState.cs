namespace Billing.Application.Payments;

public sealed record ProviderEventState(
    ProviderEventStatus Status,
    ReviewReason? Reason,
    DateTimeOffset? SetAsideAt
);
