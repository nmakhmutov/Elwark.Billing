using Billing.Domain;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Delivery;

public sealed record UnreadableBillingEvent(EventId Id, OrderId OrderId, int Attempts);
