namespace Billing.Domain.Orders;

public enum ReversalReason
{
    Unspecified = 0,
    Refund = 1,
    Chargeback = 2
}
