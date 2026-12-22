namespace Billing.Infrastructure.Persistence;

internal enum ReversalReason
{
    Unspecified = 0,
    Refund = 1,
    Chargeback = 2
}
