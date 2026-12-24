using Billing.Domain;

namespace Billing.Application.Delivery;

public sealed record ClaimedBillingEvent(ProductId ProductId, BillingEvent Event, int Attempts);
