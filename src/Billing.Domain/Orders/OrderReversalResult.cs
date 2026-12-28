namespace Billing.Domain.Orders;

public closed record OrderReversalResult
{
    public sealed record Applied : OrderReversalResult;

    public sealed record ConflictingReversal : OrderReversalResult;

    public sealed record AlreadyReversed : OrderReversalResult;

    public sealed record AmountMismatch : OrderReversalResult;
}
