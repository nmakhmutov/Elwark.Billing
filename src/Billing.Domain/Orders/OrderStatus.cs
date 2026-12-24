namespace Billing.Domain.Orders;

public enum OrderStatus
{
    Pending = 1,
    Paid = 2,
    Declined = 3,
    Reversed = 4
}
