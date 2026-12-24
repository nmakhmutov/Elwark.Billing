namespace Billing.Domain.Checkouts;

public sealed record PaymentConfirmation(
    ProviderId ProviderId,
    ProviderOrderId OrderId,
    Money Amount,
    ProviderItem? Item
);
