namespace Billing.Domain.Orders;

public sealed class OrderException : DomainException
{
    private OrderException(string code, string message)
        : base(code, message)
    {
    }

    public static OrderException InvalidRefundCheck() =>
        new(nameof(InvalidRefundCheck), "The refund check is not due or the lease is invalid.");

    public static OrderException UnsettledOrder() =>
        new(nameof(UnsettledOrder), "The order has unfinished settlements.");

    public static OrderException IdentityRequired() =>
        new(nameof(IdentityRequired), "An order requires its identifiers.");

    public static OrderException ReasonRequired() =>
        new(nameof(ReasonRequired), "A reversal requires a known reason.");
}
