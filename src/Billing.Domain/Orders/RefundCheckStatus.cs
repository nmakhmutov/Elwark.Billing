namespace Billing.Domain.Orders;

public enum RefundCheckStatus
{
    None = 0,
    Waiting = 1,
    AwaitingEvent = 2,
    Review = 3
}
