namespace Billing.Infrastructure.Persistence.Entities;

internal enum ReversalReason
{
    Unspecified = 0,
    Refund = 1,
    Chargeback = 2
}
